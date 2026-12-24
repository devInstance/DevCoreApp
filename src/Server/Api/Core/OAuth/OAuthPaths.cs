namespace DevInstance.DevCoreApp.Server.Api.Core.OAuth;

/// <summary>Routes of the MCP endpoint's OAuth authorization server (docs/mcp-oauth-plan.md §4.3).</summary>
public static class OAuthPaths
{
    public const string AuthorizationServerMetadata = "/.well-known/oauth-authorization-server";

    /// <summary>RFC 9728 metadata root; the resource's own path is appended (<c>…/mcp</c>).</summary>
    public const string ProtectedResourceMetadata = "/.well-known/oauth-protected-resource";

    public const string Register = "/oauth/register";
    public const string Authorize = "/oauth/authorize";
    public const string Token = "/oauth/token";
    public const string Revoke = "/oauth/revoke";

    /// <summary>The Desktop client's consent page (a WASM route, not a server endpoint).</summary>
    public const string ConsentPage = "/oauth/consent";

    /// <summary>
    /// CORS policy of the anonymous OAuth endpoints and the MCP endpoint: browser-based clients
    /// (the MCP Inspector) call them from their own origin. Any origin, no credentials — nothing
    /// here is authorized by a cookie.
    /// </summary>
    public const string CorsPolicy = "McpOAuth";
}
