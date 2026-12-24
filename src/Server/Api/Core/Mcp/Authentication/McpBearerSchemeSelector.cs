using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

/// <summary>
/// The forward selector of the <see cref="McpAuthenticationSchemes.Endpoint"/> policy scheme: the
/// first registered <see cref="IMcpBearerTokenScheme"/> that claims the bearer token handles it.
/// With no bearer token, or one nobody claims, the challenge scheme answers — which authenticates
/// nobody and challenges with 401.
/// </summary>
internal static class McpBearerSchemeSelector
{
    public static string Select(HttpContext context)
    {
        var token = PersonalAccessTokenAuthenticationHandler.ReadBearerToken(context.Request);
        if (!string.IsNullOrEmpty(token))
        {
            foreach (var scheme in context.RequestServices.GetServices<IMcpBearerTokenScheme>())
            {
                if (scheme.CanAuthenticate(token))
                {
                    return scheme.SchemeName;
                }
            }
        }

        return context.RequestServices.GetRequiredService<IOptions<McpEndpointAuthenticationOptions>>().Value.ChallengeScheme;
    }
}
