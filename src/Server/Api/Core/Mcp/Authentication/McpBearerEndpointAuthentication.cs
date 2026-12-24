using Microsoft.AspNetCore.Authorization;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

/// <summary>
/// The default <see cref="IMcpEndpointAuthentication"/>: the endpoint authenticates only through
/// the MCP bearer policy scheme (<see cref="McpAuthenticationSchemes.Endpoint"/>) and requires a
/// user. The host's own credentials — the WASM clients' login JWT, <c>X-Api-Key</c> — are not
/// accepted here, and an MCP token is not accepted on <c>/api</c>: each credential opens one door.
/// </summary>
public sealed class McpBearerEndpointAuthentication : IMcpEndpointAuthentication
{
    public static AuthorizationPolicy Policy { get; } = new AuthorizationPolicyBuilder(McpAuthenticationSchemes.Endpoint)
        .RequireAuthenticatedUser()
        .Build();

    public void ConfigureEndpoint(IEndpointConventionBuilder endpoint)
    {
        endpoint.RequireAuthorization(Policy);
    }
}
