using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// Registration is open: anyone may register a client and call it anything. What keeps that safe
/// is that a client gets nothing until a user approves it on the consent page, which shows the
/// name as unverified and the host the code goes to; redirect URIs are fixed here and matched
/// exactly at authorization.
/// </summary>
[BlazorService]
public class OAuthClientRegistrationService : BaseService, IOAuthClientRegistrationService
{
    public const int MaxRedirectUris = 10;
    public const int MaxClientNameLength = 100;
    public const string DefaultClientName = "Unnamed client";

    private static readonly string[] SupportedGrantTypes = [OAuthGrantTypes.AuthorizationCode, OAuthGrantTypes.RefreshToken];

    private readonly IScopeLog log;
    private readonly OAuthServerSettings settings;

    public OAuthClientRegistrationService(IScopeManager logManager,
                                          ITimeProvider timeProvider,
                                          IQueryRepositoryFactory repositoryFactory,
                                          IAuthorizationContext authorizationContext,
                                          IOptions<OAuthServerSettings> settings)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        this.settings = settings.Value;
    }

    public async Task<OAuthClientRegistrationResponse> RegisterAsync(OAuthClientRegistrationRequest request)
    {
        using var l = log.TraceScope();

        var redirectUris = request?.RedirectUris?.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList() ?? [];
        if (redirectUris.Count == 0)
        {
            throw new OAuthException(OAuthErrors.InvalidRedirectUri, "At least one redirect URI is required.");
        }
        if (redirectUris.Count > MaxRedirectUris)
        {
            throw new OAuthException(OAuthErrors.InvalidRedirectUri, $"At most {MaxRedirectUris} redirect URIs may be registered.");
        }
        foreach (var uri in redirectUris)
        {
            if (!OAuthRedirectUris.IsAcceptable(uri, settings.AllowedRedirectHosts, out var reason))
            {
                throw new OAuthException(OAuthErrors.InvalidRedirectUri, reason);
            }
        }

        // RFC 7591 §2: an omitted method means client_secret_basic.
        var authMethod = string.IsNullOrWhiteSpace(request!.TokenEndpointAuthMethod)
            ? OAuthClientAuthMethods.ClientSecretBasic
            : request.TokenEndpointAuthMethod.Trim();
        if (authMethod is not (OAuthClientAuthMethods.None or OAuthClientAuthMethods.ClientSecretPost or OAuthClientAuthMethods.ClientSecretBasic))
        {
            throw new OAuthException(OAuthErrors.InvalidClientMetadata, $"token_endpoint_auth_method \"{authMethod}\" is not supported.");
        }

        // RFC 7591's default is authorization_code alone, but this server issues a refresh token with
        // every code: say so, or a client that trusts the response would never refresh.
        var grantTypes = request.GrantTypes is { Count: > 0 } ? request.GrantTypes : [.. SupportedGrantTypes];
        var unsupportedGrant = grantTypes.FirstOrDefault(g => !SupportedGrantTypes.Contains(g));
        if (unsupportedGrant != null)
        {
            throw new OAuthException(OAuthErrors.InvalidClientMetadata, $"grant_type \"{unsupportedGrant}\" is not supported.");
        }
        if (request.ResponseTypes is { Count: > 0 } && request.ResponseTypes.Any(r => r != "code"))
        {
            throw new OAuthException(OAuthErrors.InvalidClientMetadata, "Only the \"code\" response type is supported.");
        }

        string? clientUri = null;
        if (!string.IsNullOrWhiteSpace(request.ClientUri))
        {
            if (!Uri.TryCreate(request.ClientUri.Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps || parsed.AbsoluteUri.Length > 500)
            {
                throw new OAuthException(OAuthErrors.InvalidClientMetadata, "client_uri must be an https URL.");
            }
            clientUri = parsed.AbsoluteUri;
        }

        var name = request.ClientName?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            name = DefaultClientName;
        }
        else if (name.Length > MaxClientNameLength)
        {
            name = name[..MaxClientNameLength];
        }

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetOAuthClientQuery(null!);

        var client = query.CreateNew();
        client.ClientId = OAuthTokenFormat.NewClientId();
        client.ClientName = name;
        client.ClientUri = clientUri;
        client.RedirectUris = redirectUris;
        client.TokenEndpointAuthMethod = authMethod;

        string? secret = null;
        if (authMethod != OAuthClientAuthMethods.None)
        {
            secret = OAuthTokenFormat.NewClientSecret();
            client.ClientSecretHash = OAuthTokenFormat.Hash(secret);
        }

        await query.AddAsync(client);
        l.I($"OAuth client {client.ClientId} registered: \"{name}\", {authMethod}, redirects to {string.Join(", ", redirectUris.Select(u => new Uri(u).Host).Distinct())}.");

        return new OAuthClientRegistrationResponse
        {
            ClientId = client.ClientId,
            ClientIdIssuedAt = new DateTimeOffset(DateTime.SpecifyKind(client.CreateDate, DateTimeKind.Utc)).ToUnixTimeSeconds(),
            ClientSecret = secret,
            ClientSecretExpiresAt = secret != null ? 0 : null,
            ClientName = client.ClientName,
            ClientUri = client.ClientUri,
            RedirectUris = redirectUris,
            GrantTypes = grantTypes.Distinct().ToList(),
            ResponseTypes = ["code"],
            TokenEndpointAuthMethod = authMethod
        };
    }
}
