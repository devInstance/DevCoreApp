namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

/// <summary>
/// Options of the MCP endpoint's authentication. <see cref="ChallengeScheme"/> answers an
/// unauthenticated request: the PAT scheme sends a plain <c>WWW-Authenticate: Bearer</c>; with
/// <c>Mcp:OAuth:Enabled</c> it is <see cref="McpAuthenticationSchemes.OAuthAccessToken"/>, whose
/// challenge also advertises the protected-resource metadata so MCP clients can discover the
/// authorization server.
/// </summary>
public class McpEndpointAuthenticationOptions
{
    public string ChallengeScheme { get; set; } = McpAuthenticationSchemes.PersonalAccessToken;
}
