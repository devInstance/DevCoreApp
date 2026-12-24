using System.Security.Claims;
using System.Text.Encodings.Web;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

/// <summary>
/// Authenticates <c>Authorization: Bearer pat_…</c> as the token's owner. Validation (hash lookup,
/// revocation, expiry, lock-out, organization membership) is the service layer's
/// <see cref="IPersonalAccessTokenValidator"/>; this only turns its answer into a principal.
///
/// The principal carries what the login JWT carries — the Identity user id and roles — so
/// <c>PermissionClaimsTransformation</c> adds the same permission and organization claims, plus
/// the token's organization as <see cref="PermissionClaimsTransformation.BoundOrganizationClaimType"/>,
/// which makes it the request's primary organization. Everything downstream
/// (<c>IOperationContext</c>, <c>IAuthorizationContext</c>, permission policies) then works unchanged.
/// </summary>
public sealed class PersonalAccessTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string TokenIdClaimType = "AccessTokenId";
    public const string AuthenticationMethod = "pat";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = ReadBearerToken(Request);
        if (token == null || !token.StartsWith(PersonalAccessTokenFormat.Marker, StringComparison.Ordinal))
        {
            return AuthenticateResult.NoResult();
        }

        var validator = Context.RequestServices.GetRequiredService<IPersonalAccessTokenValidator>();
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
            new(TokenIdClaimType, identity.TokenId),
            new(PermissionClaimsTransformation.BoundOrganizationClaimType, identity.OrganizationId.ToString()),
        };
        claims.AddRange(identity.Roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = ReadBearerToken(Request) == null
            ? "Bearer"
            : "Bearer error=\"invalid_token\"";
        return Task.CompletedTask;
    }

    internal static string? ReadBearerToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        return header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? header[prefix.Length..].Trim()
            : null;
    }
}
