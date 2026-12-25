using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

[BlazorService]
public class OAuthAuthorizationService : BaseService, IOAuthAuthorizationService
{
    private readonly IScopeLog log;
    private readonly IOperationContext operationContext;
    private readonly OAuthServerSettings settings;

    public OAuthAuthorizationService(IScopeManager logManager,
                                     ITimeProvider timeProvider,
                                     IQueryRepositoryFactory repositoryFactory,
                                     IAuthorizationContext authorizationContext,
                                     IOperationContext operationContext,
                                     IOptions<OAuthServerSettings> settings)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        this.operationContext = operationContext;
        this.settings = settings.Value;
    }

    // ---------- Authorization endpoint (anonymous) ----------

    public async Task<string> BeginAsync(OAuthAuthorizeRequest request)
    {
        using var l = log.TraceScope();

        // Until the client and its redirect URI are trusted, errors are shown, never redirected:
        // redirecting to an unverified URI would make this an open redirector.
        if (string.IsNullOrWhiteSpace(request.ClientId))
        {
            throw OAuthException.InvalidRequest("client_id is required.");
        }

        await using var repo = RepositoryFactory.Create();
        var client = await repo.GetOAuthClientQuery(null!).ByClientId(request.ClientId).Select().FirstOrDefaultAsync();
        if (client == null || !client.IsActive)
        {
            throw OAuthException.InvalidClient("Unknown client. Remove the connector and add it again.");
        }

        string redirectUri;
        if (string.IsNullOrWhiteSpace(request.RedirectUri))
        {
            // RFC 6749 §3.1.2.3: optional only when exactly one is registered.
            if (client.RedirectUris.Count != 1)
            {
                throw OAuthException.InvalidRequest("redirect_uri is required.");
            }
            redirectUri = client.RedirectUris[0];
        }
        else if (client.RedirectUris.Contains(request.RedirectUri, StringComparer.Ordinal))
        {
            redirectUri = request.RedirectUri;
        }
        else
        {
            throw OAuthException.InvalidRequest("redirect_uri does not match any URI registered for this client.");
        }

        OAuthException Redirected(string error, string description) =>
            new(error, description) { RedirectUri = redirectUri, State = request.State };

        if (request.ResponseType != "code")
        {
            throw Redirected(OAuthErrors.UnsupportedResponseType, "Only response_type=code is supported.");
        }
        if (string.IsNullOrEmpty(request.CodeChallenge))
        {
            throw Redirected(OAuthErrors.InvalidRequest, "PKCE is required: send code_challenge with code_challenge_method=S256.");
        }
        if (request.CodeChallengeMethod != Pkce.MethodS256)
        {
            throw Redirected(OAuthErrors.InvalidRequest, "code_challenge_method must be S256.");
        }
        if (!Pkce.IsValidChallenge(request.CodeChallenge))
        {
            throw Redirected(OAuthErrors.InvalidRequest, "code_challenge is not a valid S256 challenge.");
        }
        if (!string.IsNullOrEmpty(request.Resource) && !IsThisResource(request.Resource))
        {
            throw Redirected(OAuthErrors.InvalidTarget, "This server issues tokens only for its MCP endpoint.");
        }
        if (request.State is { Length: > 2000 })
        {
            throw Redirected(OAuthErrors.InvalidRequest, "state is too long.");
        }

        // Requested scopes are not refused: whatever the client asks for, the grant is "mcp", the
        // owner's own permissions (docs/mcp-oauth-plan.md, D4). The token response says so.
        var now = TimeProvider.CurrentTime;
        var query = repo.GetOAuthAuthorizationRequestQuery(null!);
        var pending = query.CreateNew();
        pending.OAuthClientId = client.Id;
        pending.RedirectUri = redirectUri;
        pending.State = request.State;
        pending.CodeChallenge = request.CodeChallenge;
        pending.Scope = OAuthScopes.Mcp;
        pending.Resource = string.IsNullOrEmpty(request.Resource) ? null : request.Resource;
        pending.ExpiresAt = now + settings.AuthorizationRequestLifetime;
        await query.AddAsync(pending);

        l.I($"OAuth authorization request {pending.PublicId} started for client {client.ClientId}.");
        return pending.PublicId;
    }

    // ---------- Consent (signed-in user) ----------

    public async Task<ServiceActionResult<OAuthConsentItem>> GetConsentAsync(string requestId)
    {
        using var l = log.TraceScope();
        RequireProfile();
        await using var repo = RepositoryFactory.Create();

        var pending = await LoadPendingAsync(repo, requestId);
        var organizations = await repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile!).Select()
            .Where(o => operationContext.VisibleOrganizationIds.Contains(o.Id))
            .OrderBy(o => o.Path)
            .ToListAsync();

        if (organizations.Count == 0)
        {
            throw new BusinessRuleException("Your account is not assigned to an organization, so it cannot connect apps.")
                .WithCode(ErrorCodes.ConsentNoOrganization);
        }

        return ServiceActionResult<OAuthConsentItem>.OK(new OAuthConsentItem
        {
            RequestId = pending.PublicId,
            ClientName = pending.OAuthClient!.ClientName,
            ClientUri = pending.OAuthClient.ClientUri,
            RedirectHost = new Uri(pending.RedirectUri).Authority,
            Scope = pending.Scope,
            ExpiresAt = pending.ExpiresAt,
            Organizations = organizations.Select(o => new OAuthConsentOrganization
            {
                Id = o.PublicId,
                Name = o.Name,
                IsPrimary = o.Id == operationContext.PrimaryOrganizationId
            }).ToList()
        });
    }

    public async Task<ServiceActionResult<OAuthConsentResult>> ApproveAsync(string requestId, OAuthConsentApproval approval)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        await using var repo = RepositoryFactory.Create();

        var pending = await LoadPendingAsync(repo, requestId);

        var organization = string.IsNullOrWhiteSpace(approval?.OrganizationId)
            ? null
            : await repo.GetOrganizationsQuery(profile).ByPublicId(approval.OrganizationId).Select().FirstOrDefaultAsync();
        if (organization == null || !operationContext.VisibleOrganizationIds.Contains(organization.Id))
        {
            throw new BadRequestException("Choose one of your organizations.", nameof(OAuthConsentApproval.OrganizationId))
                .WithCode(ErrorCodes.ConsentChooseOrganization);
        }

        var code = OAuthTokenFormat.NewCode();
        var now = TimeProvider.CurrentTime;
        pending.UserProfileId = profile.Id;
        pending.OrganizationId = organization.Id;
        pending.ApprovedAt = now;
        pending.CodeHash = OAuthTokenFormat.Hash(code);
        pending.CodeExpiresAt = now + settings.CodeLifetime;
        pending.UpdateDate = now;
        await repo.SaveChangesAsync();

        l.I($"OAuth authorization request {pending.PublicId} approved by user {profile.Id} for client {pending.OAuthClient!.ClientId}, organization {organization.Id}.");

        return ServiceActionResult<OAuthConsentResult>.OK(new OAuthConsentResult
        {
            RedirectUrl = OAuthRedirectUris.AppendQuery(pending.RedirectUri,
                ("code", code), ("state", pending.State), ("iss", settings.Issuer))
        });
    }

    public async Task<ServiceActionResult<OAuthConsentResult>> DenyAsync(string requestId)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        await using var repo = RepositoryFactory.Create();

        var pending = await LoadPendingAsync(repo, requestId);
        pending.UserProfileId = profile.Id;
        pending.DeniedAt = TimeProvider.CurrentTime;
        pending.UpdateDate = pending.DeniedAt.Value;
        await repo.SaveChangesAsync();

        l.I($"OAuth authorization request {pending.PublicId} denied by user {profile.Id}.");

        return ServiceActionResult<OAuthConsentResult>.OK(new OAuthConsentResult
        {
            RedirectUrl = OAuthRedirectUris.AppendQuery(pending.RedirectUri,
                ("error", OAuthErrors.AccessDenied), ("error_description", "The user declined the connection."),
                ("state", pending.State), ("iss", settings.Issuer))
        });
    }

    // ---------- Helpers ----------

    private async Task<OAuthAuthorizationRequest> LoadPendingAsync(IQueryRepository repo, string requestId)
    {
        var pending = await repo.GetOAuthAuthorizationRequestQuery(AuthorizationContext.CurrentProfile!)
            .WithClient().ByPublicId(requestId).Select().FirstOrDefaultAsync();
        if (pending == null || pending.OAuthClient == null || !pending.OAuthClient.IsActive)
        {
            throw new RecordNotFoundException("This connection request was not found. Start again from the app you are connecting.")
                .WithCode(ErrorCodes.ConsentNotFound);
        }
        if (pending.ApprovedAt.HasValue || pending.DeniedAt.HasValue)
        {
            throw new RecordConflictException("This connection request has already been answered.")
                .WithCode(ErrorCodes.ConsentAnswered);
        }
        if (pending.ExpiresAt <= TimeProvider.CurrentTime)
        {
            throw new BusinessRuleException("This connection request has expired. Start again from the app you are connecting.")
                .WithCode(ErrorCodes.ConsentExpired);
        }
        return pending;
    }

    private bool IsThisResource(string resource) =>
        string.Equals(resource.TrimEnd('/'), settings.Resource.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    private UserProfile RequireProfile() =>
        AuthorizationContext.CurrentProfile ?? throw new UnauthorizedException("Sign in to connect an app.");
}
