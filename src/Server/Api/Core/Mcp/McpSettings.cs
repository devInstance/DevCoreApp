using ModelContextProtocol.AspNetCore;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp;

/// <summary>
/// The <c>Mcp</c> configuration section: whether the host exposes an MCP (Model Context Protocol)
/// endpoint for AI clients, and where. Off by default — a deployment exposes nothing until it
/// opts in.
/// </summary>
public class McpSettings
{
    public const string SectionName = "Mcp";

    /// <summary>Maps the endpoint and registers the MCP server. Default <c>false</c>.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Route of the Streamable HTTP endpoint. Must start with <c>/</c> and must not sit under
    /// <c>/api</c> (the REST contract) or a WASM client's base path. Default <c>/mcp</c>.
    /// </summary>
    public string Path { get; set; } = "/mcp";

    /// <summary>Name reported to clients in the server info. Default: the application name.</summary>
    public string? ServerName { get; set; }

    /// <summary>
    /// How the transport tracks state between requests. <see cref="HttpServerSessionMode.Stateless"/>
    /// (the default) binds every tool call to the HTTP request that carried it — and so to that
    /// request's authenticated user — and needs no session affinity behind a load balancer.
    /// <see cref="HttpServerSessionMode.StatefulForInitializeClients"/> keeps sessions for older
    /// clients that still send the <c>initialize</c> handshake.
    /// </summary>
    public HttpServerSessionMode SessionMode { get; set; } = HttpServerSessionMode.Stateless;
}
