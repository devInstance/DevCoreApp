namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp;

/// <summary>
/// The authentication hook of the MCP endpoint: decides how a request to it is authenticated.
/// <see cref="McpServiceCollectionExtensions.MapCoreMcpServer"/> hands the mapped endpoint to the
/// registered implementation.
///
/// The default is <see cref="Authentication.McpBearerEndpointAuthentication"/>: bearer tokens only,
/// through the <see cref="Authentication.McpAuthenticationSchemes.Endpoint"/> policy scheme. A new
/// kind of token (OAuth access tokens) does not need a new hook — it is one more
/// <see cref="Authentication.IMcpBearerTokenScheme"/>. Replace the hook itself with
/// <see cref="McpServiceCollectionExtensions.AddMcpEndpointAuthentication{T}"/> only to change how
/// the endpoint is guarded. An implementation must leave the endpoint requiring an authenticated
/// user: tools run as that user, and the invocation filter refuses any call without one regardless.
/// </summary>
public interface IMcpEndpointAuthentication
{
    void ConfigureEndpoint(IEndpointConventionBuilder endpoint);
}
