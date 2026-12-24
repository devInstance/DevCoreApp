namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

/// <summary>
/// One kind of bearer token the MCP endpoint accepts, and the authentication scheme that validates
/// it. Register implementations with <c>services.AddMcpBearerTokenScheme&lt;T&gt;()</c>; the endpoint's
/// policy scheme asks each in turn and forwards to the first that claims the token.
///
/// Personal access tokens (<c>pat_…</c>) are the first; OAuth access tokens (<c>oat_…</c>,
/// <see cref="OAuthAccessTokenBearerScheme"/>) are added alongside them the same way when
/// <c>Mcp:OAuth:Enabled</c>, together with <see cref="McpEndpointAuthenticationOptions.ChallengeScheme"/>
/// for discovery. The endpoint itself does not change.
/// </summary>
public interface IMcpBearerTokenScheme
{
    string SchemeName { get; }

    /// <summary>Cheap and offline: decides by the token's shape, never by a lookup.</summary>
    bool CanAuthenticate(string token);
}
