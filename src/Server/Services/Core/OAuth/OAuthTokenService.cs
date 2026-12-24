using System;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// Tokens are opaque and stored only as hashes (docs/mcp-oauth-plan.md, D1). Codes and refresh
/// tokens are single use; presenting a spent one is treated as theft and revokes the grant —
/// except a refresh token presented again within <see cref="RefreshRotationGrace"/> of its use,
/// which is a client retrying a refresh whose answer it lost.
///
/// The endpoints are anonymous, so the organization query filter is not in force and lookups by
/// hash span every organization, as they must; rows written here carry the grant's organization
/// explicitly.
/// </summary>
[BlazorService]
public class OAuthTokenService : BaseService, IOAuthTokenService
{
    public static readonly TimeSpan RefreshRotationGrace = TimeSpan.FromSeconds(60);

    /// <summary><c>LastUsedAt</c> of a client is rewritten at most this often.</summary>
    public static readonly TimeSpan LastUsedResolution = TimeSpan.FromMinutes(1);

    private readonly IScopeLog log;
    private readonly OAuthServerSettings settings;
    private readonly ITokenOwnerVerifier ownerVerifier;

    public OAuthTokenService(IScopeManager logManager,
                             ITimeProvider timeProvider,
                             IQueryRepositoryFactory repositoryFactory,
                             IAuthorizationContext authorizationContext,
                             ITokenOwnerVerifier ownerVerifier,
                             IOptions<OAuthServerSettings> settings)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        this.ownerVerifier = ownerVerifier;
        this.settings = settings.Value;
    }

    public async Task<OAuthTokenResponse> ExchangeAsync(OAuthTokenRequest request)
    {
        using var l = log.TraceScope();
        return request.GrantType switch
        {
            OAuthGrantTypes.AuthorizationCode => await ExchangeCodeAsync(request, l),
            OAuthGrantTypes.RefreshToken => await RefreshAsync(request, l),
            null or "" => throw OAuthException.InvalidRequest("grant_type is required."),
            _ => throw new OAuthException(OAuthErrors.UnsupportedGrantType, $"grant_type \"{request.GrantType}\" is not supported.")
        };
    }

    public async Task RevokeAsync(string? token, string? clientId, string? clientSecret)
    {
        using var l = log.TraceScope();
        await using var repo = RepositoryFactory.Create();
        var client = await AuthenticateClientAsync(repo, clientId, clientSecret);

        if (string.IsNullOrEmpty(token))
        {
            throw OAuthException.InvalidRequest("token is required.");
        }

        var tokenQuery = repo.GetOAuthTokenQuery(null!);
        var record = await tokenQuery.Clone().WithGrant().ByTokenHash(OAuthTokenFormat.Hash(token)).Select().FirstOrDefaultAsync();
        if (record?.OAuthGrant == null || record.OAuthGrant.OAuthClientId != client.Id)
        {
            return;
        }

        var now = TimeProvider.CurrentTime;
        if (record.Kind == OAuthTokenKind.Refresh)
        {
            await RevokeGrantAsync(repo, record.OAuthGrant, now, l, "the client revoked its refresh token");
        }
        else if (record.ExpiresAt > now)
        {
            record.ExpiresAt = now;
            record.UpdateDate = now;
            await repo.SaveChangesAsync();
        }
    }

    // ---------- authorization_code ----------

    private async Task<OAuthTokenResponse> ExchangeCodeAsync(OAuthTokenRequest request, IScopeLog l)
    {
        if (string.IsNullOrEmpty(request.Code) || string.IsNullOrEmpty(request.CodeVerifier))
        {
            throw OAuthException.InvalidRequest("code and code_verifier are required.");
        }

        await using var repo = RepositoryFactory.Create();
        var client = await AuthenticateClientAsync(repo, request.ClientId, request.ClientSecret);
        var now = TimeProvider.CurrentTime;

        var requestQuery = repo.GetOAuthAuthorizationRequestQuery(null!);
        var authorization = await requestQuery.Clone().ByCodeHash(OAuthTokenFormat.Hash(request.Code)).Select().FirstOrDefaultAsync();
        if (authorization == null || authorization.OAuthClientId != client.Id)
        {
            throw OAuthException.InvalidGrant("The authorization code is invalid.");
        }

        if (authorization.RedeemedAt.HasValue)
        {
            // RFC 6749 §4.1.2: a code used twice revokes what it produced.
            if (authorization.OAuthGrantId is Guid grantId)
            {
                var grant = await repo.GetOAuthGrantQuery(null!).ById(grantId).Select().FirstOrDefaultAsync();
                if (grant != null)
                {
                    await RevokeGrantAsync(repo, grant, now, l, $"its authorization code {authorization.PublicId} was presented again");
                }
            }
            throw OAuthException.InvalidGrant("The authorization code has already been used.");
        }
        if (authorization.CodeExpiresAt is not DateTime codeExpiry || codeExpiry <= now
            || authorization.UserProfileId is not Guid userProfileId || authorization.OrganizationId is not Guid organizationId)
        {
            throw OAuthException.InvalidGrant("The authorization code has expired.");
        }
        // RFC 6749 §4.1.3 requires it when the authorization request had one; a client that omitted
        // it there (one registered URI) may omit it here, and anything sent must match.
        if (!string.IsNullOrEmpty(request.RedirectUri) && request.RedirectUri != authorization.RedirectUri)
        {
            throw OAuthException.InvalidGrant("redirect_uri does not match the authorization request.");
        }
        if (!Pkce.Verify(request.CodeVerifier, authorization.CodeChallenge))
        {
            throw OAuthException.InvalidGrant("code_verifier does not match the code challenge.");
        }
        RequireThisResource(request.Resource);

        authorization.RedeemedAt = now;
        authorization.UpdateDate = now;
        await repo.SaveChangesAsync();

        var grantQuery = repo.GetOAuthGrantQuery(null!);
        var newGrant = grantQuery.CreateNew();
        newGrant.OAuthClientId = client.Id;
        newGrant.UserProfileId = userProfileId;
        newGrant.OrganizationId = organizationId;
        newGrant.Scope = authorization.Scope;
        newGrant.LastUsedAt = now;
        await grantQuery.AddAsync(newGrant);

        authorization.OAuthGrantId = newGrant.Id;
        await repo.SaveChangesAsync();

        var response = await IssuePairAsync(repo, newGrant, now);
        await TouchClientAsync(repo, client, now, l);

        l.I($"OAuth grant {newGrant.PublicId} created for user profile {userProfileId}, client {client.ClientId}, organization {organizationId}.");
        return response;
    }

    // ---------- refresh_token ----------

    private async Task<OAuthTokenResponse> RefreshAsync(OAuthTokenRequest request, IScopeLog l)
    {
        if (string.IsNullOrEmpty(request.RefreshToken))
        {
            throw OAuthException.InvalidRequest("refresh_token is required.");
        }

        await using var repo = RepositoryFactory.Create();
        var client = await AuthenticateClientAsync(repo, request.ClientId, request.ClientSecret);
        var now = TimeProvider.CurrentTime;

        var tokenQuery = repo.GetOAuthTokenQuery(null!);
        var current = OAuthTokenFormat.LooksLikeRefreshToken(request.RefreshToken)
            ? await tokenQuery.Clone().WithGrant().ByTokenHash(OAuthTokenFormat.Hash(request.RefreshToken)).Select().FirstOrDefaultAsync()
            : null;
        var grant = current?.OAuthGrant;
        if (current == null || current.Kind != OAuthTokenKind.Refresh || grant == null || grant.OAuthClientId != client.Id)
        {
            throw OAuthException.InvalidGrant("The refresh token is invalid.");
        }
        if (grant.RevokedAt.HasValue || !grant.IsActive)
        {
            throw OAuthException.InvalidGrant("The connection has been revoked. Connect the app again.");
        }
        if (current.ConsumedAt is DateTime consumedAt)
        {
            if (now - consumedAt > RefreshRotationGrace)
            {
                await RevokeGrantAsync(repo, grant, now, l, $"its spent refresh token {current.PublicId} was presented again");
            }
            throw OAuthException.InvalidGrant("The refresh token has already been used.");
        }
        if (current.ExpiresAt <= now)
        {
            throw OAuthException.InvalidGrant("The refresh token has expired. Connect the app again.");
        }
        RequireThisResource(request.Resource);

        if (grant.UserProfile == null)
        {
            throw OAuthException.InvalidGrant("The connection's owner no longer exists.");
        }
        var verification = await ownerVerifier.VerifyAsync(grant.UserProfile.ApplicationUserId, grant.OrganizationId);
        if (!verification.Succeeded)
        {
            l.I($"Refresh refused for OAuth grant {grant.PublicId}: {verification.FailureReason}");
            throw OAuthException.InvalidGrant("The connection's owner can no longer use it.");
        }

        current.ConsumedAt = now;
        current.UpdateDate = now;
        await repo.SaveChangesAsync();

        var (response, refreshId) = await IssuePairWithIdAsync(repo, grant, now);
        current.ReplacedById = refreshId;
        await repo.SaveChangesAsync();

        await TouchClientAsync(repo, client, now, l);
        return response;
    }

    // ---------- Helpers ----------

    /// <summary>
    /// Finds the client and checks its credentials the way it registered: a confidential client must
    /// present its secret (form or Basic header — the endpoint folds both into the request); a public
    /// client relies on PKCE alone.
    /// </summary>
    private static async Task<OAuthClient> AuthenticateClientAsync(IQueryRepository repo, string? clientId, string? clientSecret)
    {
        if (string.IsNullOrEmpty(clientId))
        {
            throw OAuthException.InvalidClient("client_id is required.");
        }

        var client = await repo.GetOAuthClientQuery(null!).ByClientId(clientId).Select().FirstOrDefaultAsync();
        if (client == null || !client.IsActive)
        {
            throw OAuthException.InvalidClient("Unknown client.");
        }
        if (client.ClientSecretHash != null && !OAuthTokenFormat.MatchesHash(clientSecret, client.ClientSecretHash))
        {
            throw OAuthException.InvalidClient("Client authentication failed.");
        }
        return client;
    }

    private void RequireThisResource(string? resource)
    {
        if (!string.IsNullOrEmpty(resource)
            && !string.Equals(resource.TrimEnd('/'), settings.Resource.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            throw new OAuthException(OAuthErrors.InvalidTarget, "This server issues tokens only for its MCP endpoint.");
        }
    }

    private async Task<OAuthTokenResponse> IssuePairAsync(IQueryRepository repo, OAuthGrant grant, DateTime now) =>
        (await IssuePairWithIdAsync(repo, grant, now)).Response;

    private async Task<(OAuthTokenResponse Response, Guid RefreshId)> IssuePairWithIdAsync(IQueryRepository repo, OAuthGrant grant, DateTime now)
    {
        var query = repo.GetOAuthTokenQuery(null!);
        var accessToken = OAuthTokenFormat.NewAccessToken();
        var refreshToken = OAuthTokenFormat.NewRefreshToken();

        var access = query.CreateNew();
        access.OAuthGrantId = grant.Id;
        access.OrganizationId = grant.OrganizationId;
        access.Kind = OAuthTokenKind.Access;
        access.TokenHash = OAuthTokenFormat.Hash(accessToken);
        access.ExpiresAt = now + settings.AccessTokenLifetime;
        await query.AddAsync(access);

        var refresh = query.CreateNew();
        refresh.OAuthGrantId = grant.Id;
        refresh.OrganizationId = grant.OrganizationId;
        refresh.Kind = OAuthTokenKind.Refresh;
        refresh.TokenHash = OAuthTokenFormat.Hash(refreshToken);
        refresh.ExpiresAt = now + settings.RefreshTokenLifetime;
        await query.AddAsync(refresh);

        return (new OAuthTokenResponse
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresIn = (int)settings.AccessTokenLifetime.TotalSeconds,
            Scope = grant.Scope
        }, refresh.Id);
    }

    private async Task RevokeGrantAsync(IQueryRepository repo, OAuthGrant grant, DateTime now, IScopeLog l, string reason)
    {
        if (grant.RevokedAt.HasValue)
        {
            return;
        }
        grant.RevokedAt = now;
        grant.RevokedById = null;
        grant.UpdateDate = now;
        await repo.SaveChangesAsync();
        l.W($"OAuth grant {grant.PublicId} revoked because {reason}.");
    }

    private static async Task TouchClientAsync(IQueryRepository repo, OAuthClient client, DateTime now, IScopeLog l)
    {
        // Best effort, like LastUsedAt on tokens: never fail a token request for it.
        try
        {
            await repo.GetOAuthClientQuery(null!).TouchLastUsedAsync(client.Id, now, now - LastUsedResolution);
        }
        catch (Exception ex)
        {
            l.W($"Could not record use of OAuth client {client.ClientId}: {ex.GetType().Name}");
        }
    }
}
