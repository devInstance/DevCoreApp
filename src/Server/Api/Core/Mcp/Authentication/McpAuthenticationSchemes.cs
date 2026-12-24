namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

/// <summary>Authentication scheme names of the MCP endpoint.</summary>
public static class McpAuthenticationSchemes
{
    /// <summary>
    /// The policy scheme the endpoint authenticates with. It inspects the bearer token and forwards
    /// to the scheme that recognizes it (<see cref="IMcpBearerTokenScheme"/>), so a new kind of token
    /// is one more registration, not a change to the endpoint.
    /// </summary>
    public const string Endpoint = "Mcp";

    /// <summary>Personal access tokens (<c>pat_…</c>).</summary>
    public const string PersonalAccessToken = "McpPersonalAccessToken";

    /// <summary>
    /// OAuth access tokens (<c>oat_…</c>) from the endpoint's own authorization server; registered
    /// only while <c>Mcp:OAuth:Enabled</c>, and then also the challenge scheme.
    /// </summary>
    public const string OAuthAccessToken = "McpOAuthAccessToken";
}
