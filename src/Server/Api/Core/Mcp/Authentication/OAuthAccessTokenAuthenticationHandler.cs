using System.Security.Claims;
using System.Text.Encodings.Web;
using DevInstance.DevCoreApp.Server.Api.Core.OAuth;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

/// <summary>
/// Authenticates <c>Authorization: Bearer oat_…</c> — an access token issued by the MCP endpoint's
/// own authorization server (docs/mcp-oauth-plan.md) — as the grant's owner. Validation is
/// <see cref="IOAuthAccessTokenValidator"/>; the principal is built exactly like the personal access
/// token's (<see cref="PersonalAccessTokenAuthenticationHandler"/>), so permissions, the bound
/// organization and every tool behave the same whichever kind of token the client holds.
///
/// It is also the endpoint's challenge scheme while OAuth is enabled: every <c>401</c> from the MCP
/// endpoint — no token, an expired one, a rejected PAT — carries
/// <c>resource_metadata="…/.well-known/oauth-protected-resource/mcp"</c> (RFC 9728 §5.1), which is how
/// a client that has never seen this server finds its authorization server.
/// </summary>
public sealed class OAuthAccessTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string GrantIdClaimType = "OAuthGrantId";
    public const string AuthenticationMethod = "oauth";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = PersonalAccessTokenAuthenticationHandler.ReadBearerToken(Request);
        if (token == null || !OAuthTokenFormat.LooksLikeAccessToken(token))
        {
            return AuthenticateResult.NoResult();
        }

        var validator = Context.RequestServices.GetRequiredService<IOAuthAccessTokenValidator>();
        var result = await validator.ValidateAsync(token);
        if (!result.Succeeded)
        {
            // The reason goes to the server log only; the client gets a bare invalid_token.
            return AuthenticateResult.Fail(result.FailureReason ?? "Invalid access token.");
        }

        var identity = result.Identity!;
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, identity.ApplicationUserId.ToString()),
            new(ClaimTypes.Name, identity.UserName),
            new(ClaimTypes.AuthenticationMethod, AuthenticationMethod),
            new(GrantIdClaimType, identity.GrantId),
            new(PermissionClaimsTransformation.BoundOrganizationClaimType, identity.OrganizationId.ToString()),
        };
        claims.AddRange(identity.Roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var settings = Context.RequestServices.GetRequiredService<IOptions<OAuthServerSettings>>().Value;
        var mcp = Context.RequestServices.GetRequiredService<IOptions<McpSettings>>().Value;
        var metadata = settings.Issuer + OAuthPaths.ProtectedResourceMetadata + mcp.Path;

        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = PersonalAccessTokenAuthenticationHandler.ReadBearerToken(Request) == null
            ? $"Bearer resource_metadata=\"{metadata}\", scope=\"{OAuthScopes.Mcp}\""
            : $"Bearer error=\"invalid_token\", resource_metadata=\"{metadata}\"";
        return Task.CompletedTask;
    }
}
