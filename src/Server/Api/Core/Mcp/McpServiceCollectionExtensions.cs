using System.Reflection;
using System.Text.Json;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp.Tools;
using DevInstance.DevCoreApp.Server.Api.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Utils.Core.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp;

/// <summary>
/// Wiring for the MCP server hosted inside the API host (Streamable HTTP, the official
/// <c>ModelContextProtocol.AspNetCore</c> SDK).
///
/// <list type="number">
/// <item>The host calls <see cref="AddCoreMcpServer"/> and, after its other endpoints,
/// <see cref="MapCoreMcpServer"/>. Both do nothing unless <c>Mcp:Enabled</c> is true.</item>
/// <item>Feature modules contribute tools with <see cref="AddMcpTools{TTools}"/> or
/// <see cref="AddMcpToolsFromAssembly"/>, from their own registration code and in any order
/// relative to the host's call: each tool is its own service registration, which the server
/// collects when it starts.</item>
/// </list>
///
/// A tool class is an ordinary <c>[McpServerToolType]</c> class whose <c>[McpServerTool]</c>
/// methods take application services as parameters (resolved per call from the request's DI
/// scope) and call them exactly as a controller would. Put
/// <c>[Authorize(Policy = PermissionDefinitions.…)]</c> on the class or method, the same policy the
/// matching controller action carries: it is enforced on the call and hides the tool from
/// <c>tools/list</c> for a user without the permission.
/// </summary>
public static class McpServiceCollectionExtensions
{
    /// <summary>
    /// JSON options for tool arguments and results: the SDK defaults plus the <c>/api</c> rule that
    /// every <see cref="DateTime"/> on the wire is UTC.
    /// </summary>
    public static JsonSerializerOptions ToolSerializerOptions { get; } = CreateToolSerializerOptions();

    /// <summary>
    /// Binds <c>Mcp</c> and, when enabled, registers the MCP server: Streamable HTTP transport,
    /// <c>[Authorize]</c> support on tools, the invocation filter (logging + error mapping), and the
    /// endpoint's bearer authentication with personal access tokens as its first token kind, and —
    /// with <c>Mcp:OAuth:Enabled</c> — the OAuth authorization server and its access tokens.
    /// Registers one tool of its own, <c>whoami</c>.
    /// </summary>
    public static IServiceCollection AddCoreMcpServer(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(McpSettings.SectionName);
        services.Configure<McpSettings>(section);
        services.TryAddSingleton<IMcpEndpointAuthentication, McpBearerEndpointAuthentication>();

        var settings = section.Get<McpSettings>() ?? new McpSettings();
        if (!settings.Enabled)
        {
            return services;
        }

        ValidatePath(settings.Path);

        services.AddHttpContextAccessor();
        services.TryAddSingleton<McpToolInvocationFilter>();
        AddEndpointAuthentication(services);
        services.AddCoreMcpOAuth(configuration, settings);

        services.AddMcpServer(options =>
            {
                options.ServerInfo = new()
                {
                    Name = string.IsNullOrWhiteSpace(settings.ServerName)
                        ? Assembly.GetEntryAssembly()?.GetName().Name ?? "DevCoreApp"
                        : settings.ServerName,
                    Version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0.0"
                };
            })
            .WithHttpTransport(options => options.SessionMode = settings.SessionMode)
            .WithRequestFilters(filters => filters.AddCallToolFilter(next =>
            {
                // Resolved on first use: the pipeline is built before any request scope exists.
                McpRequestHandler<CallToolRequestParams, CallToolResult>? wrapped = null;
                return (context, cancellationToken) =>
                    (wrapped ??= context.Services!.GetRequiredService<McpToolInvocationFilter>().WrapToolCall(next))(context, cancellationToken);
            }))
            // Sees the tools/call messages the SDK refuses before the filter above runs.
            .WithMessageFilters(filters => filters.AddIncomingFilter(next =>
            {
                McpMessageHandler? wrapped = null;
                return (context, cancellationToken) =>
                    (wrapped ??= context.Services!.GetRequiredService<McpToolInvocationFilter>().WrapIncomingMessage(next))(context, cancellationToken);
            }))
            // Honors [Authorize]/[AllowAnonymous] on tools through the host's policy provider, so
            // permission keys work exactly as on controllers. A refused call is logged by the message
            // filter above (the SDK checks [Authorize] before any call-tool filter runs).
            .AddAuthorizationFilters();

        services.AddMcpTools<WhoAmITool>();
        return services;
    }

    /// <summary>
    /// Replaces the endpoint authentication hook (default: MCP bearer tokens only, authenticated
    /// user required). See <see cref="IMcpEndpointAuthentication"/>.
    /// </summary>
    public static IServiceCollection AddMcpEndpointAuthentication<T>(this IServiceCollection services)
        where T : class, IMcpEndpointAuthentication
    {
        services.RemoveAll<IMcpEndpointAuthentication>();
        services.AddSingleton<IMcpEndpointAuthentication, T>();
        return services;
    }

    /// <summary>
    /// Adds a kind of bearer token the endpoint accepts (see <see cref="IMcpBearerTokenScheme"/>).
    /// The scheme it names must be registered with <c>AddAuthentication()</c> by the caller.
    /// </summary>
    public static IServiceCollection AddMcpBearerTokenScheme<T>(this IServiceCollection services)
        where T : class, IMcpBearerTokenScheme
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IMcpBearerTokenScheme, T>());
        return services;
    }

    /// <summary>
    /// The endpoint's policy scheme, which forwards each request to the scheme that recognizes its
    /// bearer token, and the first such scheme: personal access tokens.
    /// </summary>
    private static void AddEndpointAuthentication(IServiceCollection services)
    {
        services.AddOptions<McpEndpointAuthenticationOptions>();
        services.AddMcpBearerTokenScheme<PersonalAccessTokenBearerScheme>();

        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, PersonalAccessTokenAuthenticationHandler>(
                McpAuthenticationSchemes.PersonalAccessToken, null)
            .AddPolicyScheme(McpAuthenticationSchemes.Endpoint, McpAuthenticationSchemes.Endpoint, options =>
            {
                options.ForwardDefaultSelector = McpBearerSchemeSelector.Select;
            });
        // Challenge (401 + WWW-Authenticate) goes to the configured scheme even when a token was
        // presented that a token scheme rejected, so the response carries what a client needs to
        // recover (for OAuth: where the authorization server is).
        services.AddOptions<PolicySchemeOptions>(McpAuthenticationSchemes.Endpoint)
            .Configure<IOptions<McpEndpointAuthenticationOptions>>((options, mcp) => options.ForwardChallenge = mcp.Value.ChallengeScheme);
    }

    /// <summary>
    /// Contributes the <c>[McpServerTool]</c> methods of <typeparamref name="TTools"/>. Harmless
    /// when MCP is disabled: nothing reads the registrations.
    /// </summary>
    public static IServiceCollection AddMcpTools<TTools>(this IServiceCollection services)
    {
        new ToolRegistrationBuilder(services).WithTools<TTools>(ToolSerializerOptions);
        return services;
    }

    /// <summary>Contributes the tools of every <c>[McpServerToolType]</c> class in <paramref name="assembly"/>.</summary>
    public static IServiceCollection AddMcpToolsFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        new ToolRegistrationBuilder(services).WithToolsFromAssembly(assembly, ToolSerializerOptions);
        return services;
    }

    /// <summary>
    /// Maps the Streamable HTTP endpoint at <c>Mcp:Path</c> and applies the authentication hook.
    /// Call after <c>UseAuthentication</c>/<c>UseAuthorization</c> and before any SPA fallback.
    /// Returns <c>null</c> when MCP is disabled.
    /// </summary>
    public static IEndpointConventionBuilder? MapCoreMcpServer(this IEndpointRouteBuilder endpoints)
    {
        var settings = endpoints.ServiceProvider.GetRequiredService<IOptions<McpSettings>>().Value;
        if (!settings.Enabled)
        {
            return null;
        }

        var endpoint = endpoints.MapMcp(settings.Path);
        endpoints.ServiceProvider.GetRequiredService<IMcpEndpointAuthentication>().ConfigureEndpoint(endpoint);
        endpoints.MapCoreMcpOAuth(settings, endpoint);

        endpoints.ServiceProvider.GetRequiredService<IScopeManager>()
            .CreateLogger(typeof(McpServiceCollectionExtensions).Name)
            .I($"MCP endpoint mapped at {settings.Path} ({settings.SessionMode}).");
        return endpoint;
    }

    private static void ValidatePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/') || path == "/")
        {
            throw new InvalidOperationException($"{McpSettings.SectionName}:Path must be a route below the root, such as \"/mcp\"; got \"{path}\".");
        }
        if (new PathString(path).StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{McpSettings.SectionName}:Path must not sit under /api, which is the REST contract.");
        }
    }

    private static JsonSerializerOptions CreateToolSerializerOptions()
    {
        var options = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions);
        options.Converters.Add(new UtcDateTimeJsonConverter());
        options.MakeReadOnly();
        return options;
    }

    /// <summary>
    /// The SDK's <c>WithTools</c> extensions only add <c>McpServerTool</c> registrations to the
    /// service collection; this builder lets a module call them without the host's
    /// <c>AddMcpServer</c> builder in hand.
    /// </summary>
    private sealed class ToolRegistrationBuilder(IServiceCollection services) : IMcpServerBuilder
    {
        public IServiceCollection Services { get; } = services;
    }
}
