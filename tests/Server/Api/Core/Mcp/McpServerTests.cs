using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Api.Core.Controllers;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using Microsoft.AspNetCore.Http;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Server.Services.Core.UserAdmin;
using DevInstance.DevCoreApp.Shared.Model.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Mcp;

/// <summary>
/// The Core MCP server end to end over Streamable HTTP, with the official SDK client: the
/// configuration switch, authentication, permission policies on tools, exception mapping and the
/// per-invocation log entry.
/// </summary>
public class McpServerTests
{
    private const string PermissionsHeader = "X-Test-Permissions";
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    /// <summary>
    /// The same host for another feature's tool tests: real MCP authentication with a test token,
    /// plus whatever <paramref name="configure"/> registers (the tools and the services they take).
    /// </summary>
    internal static async Task<(WebApplication App, HttpClient Http)> StartHostAsync(Action<IServiceCollection> configure)
    {
        var (app, http, _) = await StartAsync(configure: configure);
        return (app, http);
    }

    /// <summary>A client authenticated with a token whose owner holds <paramref name="permissions"/>.</summary>
    internal static Task<McpClient> ConnectAsTestUserAsync(WebApplication app, HttpClient http, params string[] permissions) =>
        ConnectAsync(app, http, permissions);

    private static async Task<(WebApplication App, HttpClient Http, CapturingScopeManager Log)> StartAsync(bool enabled = true, Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mcp:Enabled"] = enabled.ToString(),
            ["Mcp:Path"] = "/mcp",
            // appsettings.json (copied to the test output) enables OAuth; these hosts register none of its services.
            ["Mcp:OAuth:Enabled"] = "false",
        });

        var log = new CapturingScopeManager();
        builder.Services.AddSingleton<IScopeManager>(log);
        builder.Services.AddSingleton<IOperationContext, FixedOperationContext>();
        builder.Services.AddSingleton<ICurrentUserService, FakeCurrentUserService>();
        // MCP authentication runs for real (policy scheme → PAT handler); only the database-backed
        // parts are faked: the validator, and the transformation that turns roles into permissions.
        builder.Services.AddSingleton<FakeTokenValidator>();
        builder.Services.AddSingleton<IPersonalAccessTokenValidator>(sp => sp.GetRequiredService<FakeTokenValidator>());
        builder.Services.AddSingleton<IClaimsTransformation, RolesAsPermissions>();
        // The host's own credential (standing in for its login JWT): must NOT open the MCP endpoint.
        builder.Services.AddAuthentication(TestAuthHandler.Scheme)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Scheme, null);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();

        // A feature module registering its tools before the host's call — order must not matter.
        builder.Services.AddMcpTools<TestTools>();
        configure?.Invoke(builder.Services);
        builder.Services.AddCoreMcpServer(builder.Configuration);

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapCoreMcpServer();
        await app.StartAsync();
        return (app, app.GetTestClient(), log);
    }

    /// <summary>Connects with a personal access token whose owner holds <paramref name="permissions"/>.</summary>
    private static Task<McpClient> ConnectAsync(WebApplication app, HttpClient http, params string[] permissions)
    {
        var token = app.Services.GetRequiredService<FakeTokenValidator>().Issue(permissions);
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(http.BaseAddress!, "mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + token },
        }, http, null, ownsHttpClient: false);
        return McpClient.CreateAsync(transport);
    }

    private static HttpRequestMessage ListToolsRequest(string? authorization = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "mcp")
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (authorization != null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }
        return request;
    }

    private static string Text(CallToolResult result) =>
        string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));

    [Fact]
    public async Task disabled_maps_no_endpoint()
    {
        var (app, http, _) = await StartAsync(enabled: false);
        await using var _app = app;

        var response = await http.PostAsync("mcp", new StringContent("{}"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task anonymous_request_is_401()
    {
        var (app, http, _) = await StartAsync();
        await using var _app = app;

        var response = await http.SendAsync(ListToolsRequest());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task an_unknown_personal_access_token_is_401_invalid_token()
    {
        var (app, http, _) = await StartAsync();
        await using var _app = app;

        var response = await http.SendAsync(ListToolsRequest("Bearer " + PersonalAccessTokenFormat.Generate()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("invalid_token", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task a_bearer_token_no_scheme_claims_is_401()
    {
        var (app, http, _) = await StartAsync();
        await using var _app = app;

        var response = await http.SendAsync(ListToolsRequest("Bearer eyJhbGciOiJIUzI1NiJ9.e30.c2ln"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task the_hosts_own_credentials_do_not_open_the_mcp_endpoint()
    {
        var (app, http, _) = await StartAsync();
        await using var _app = app;

        var request = ListToolsRequest();
        request.Headers.Add(PermissionsHeader, "Test.Thing.Edit");
        var response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task a_token_authenticates_as_its_owner_bound_to_its_organization()
    {
        var (app, http, _) = await StartAsync();
        await using var _app = app;
        await using var client = await ConnectAsync(app, http);

        var result = await client.CallToolAsync("caller");

        Assert.NotEqual(true, result.IsError);
        var text = Text(result);
        Assert.Contains($"user={FakeTokenValidator.ApplicationUserId}", text);
        Assert.Contains($"org={OrganizationId}", text);
        Assert.Contains($"method={PersonalAccessTokenAuthenticationHandler.AuthenticationMethod}", text);
    }

    [Fact]
    public async Task whoami_answers_through_the_current_user_service()
    {
        var (app, http, _) = await StartAsync();
        await using var _app = app;
        await using var client = await ConnectAsync(app, http);

        var result = await client.CallToolAsync("whoami");

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("user-public-id", Text(result));
        Assert.Contains("Ada Lovelace", Text(result));
        Assert.Contains("Test.Thing.View", Text(result));
    }

    [Fact]
    public async Task permission_gated_tool_is_hidden_and_refused_without_the_permission()
    {
        var (app, http, log) = await StartAsync();
        await using var _app = app;

        await using (var without = await ConnectAsync(app, http))
        {
            var tools = await without.ListToolsAsync();
            Assert.Contains(tools, t => t.Name == "whoami");
            Assert.DoesNotContain(tools, t => t.Name == "gated");

            var refused = await CallOrProtocolError(without, "gated");
            Assert.True(refused is null || refused.IsError == true);
            // Refused before the tool ran, but still one log entry.
            var entry = Assert.Single(log.Lines, l => l.Contains("MCP tool 'gated'"));
            Assert.Contains(McpToolInvocationFilter.OutcomeRejected, entry);
        }

        await using var with = await ConnectAsync(app, http, TestTools.Permission);
        Assert.Contains(await with.ListToolsAsync(), t => t.Name == "gated");
        var allowed = await with.CallToolAsync("gated");
        Assert.NotEqual(true, allowed.IsError);
        Assert.Contains("ok", Text(allowed));
    }

    [Theory]
    [InlineData("not_found", "Record not found: Thing 42 does not exist")]
    [InlineData("business_rule", "Deal is already closed")]
    [InlineData("failed_service_result", "Name: Name is required")]
    public async Task application_exceptions_become_clean_tool_errors(string tool, string expected)
    {
        var (app, http, _) = await StartAsync();
        await using var _app = app;
        await using var client = await ConnectAsync(app, http);

        var result = await client.CallToolAsync(tool);

        Assert.True(result.IsError);
        Assert.Equal(expected, Text(result));
    }

    [Fact]
    public async Task unexpected_exception_never_leaks_message_or_stack()
    {
        var (app, http, log) = await StartAsync();
        await using var _app = app;
        await using var client = await ConnectAsync(app, http);

        var result = await client.CallToolAsync("crash");

        Assert.True(result.IsError);
        var text = Text(result);
        Assert.StartsWith(McpToolErrors.UnexpectedMessage, text);
        Assert.DoesNotContain("connection string", text);
        Assert.DoesNotContain(" at ", text);
        // ...but the server log has it.
        Assert.Contains(log.Lines, l => l.Contains("'crash'") && l.Contains("connection string"));
    }

    [Fact]
    public async Task every_invocation_is_logged_with_user_tenant_tool_outcome_and_duration_but_no_payload()
    {
        var (app, http, log) = await StartAsync();
        await using var _app = app;
        await using var client = await ConnectAsync(app, http);

        await client.CallToolAsync("echo", new Dictionary<string, object?> { ["secret"] = "do-not-log-me" });
        await client.CallToolAsync("not_found");

        var success = Assert.Single(log.Lines, l => l.Contains("MCP tool 'echo'"));
        Assert.Contains("Success", success);
        Assert.Contains(UserId.ToString(), success);
        Assert.Contains(OrganizationId.ToString(), success);
        Assert.Matches(@"in \d+ ms", success);
        Assert.DoesNotContain(log.Lines, l => l.Contains("do-not-log-me"));

        var failure = Assert.Single(log.Lines, l => l.Contains("MCP tool 'not_found'"));
        Assert.Contains("Http404", failure);
    }

    private static async Task<CallToolResult?> CallOrProtocolError(McpClient client, string tool)
    {
        try
        {
            return await client.CallToolAsync(tool);
        }
        catch (ModelContextProtocol.McpException)
        {
            return null;
        }
    }

    [McpServerToolType]
    [Authorize]
    public sealed class TestTools
    {
        public const string Permission = "Test.Thing.Edit";

        [McpServerTool(Name = "gated"), Description("Needs a permission.")]
        [Authorize(Policy = Permission)]
        public static string Gated() => "ok";

        [McpServerTool(Name = "echo"), Description("Echoes.")]
        public static string Echo(string secret) => secret.Length.ToString();

        [McpServerTool(Name = "not_found"), Description("Throws not found.")]
        public static string NotFound() => throw new RecordNotFoundException("Thing 42 does not exist");

        [McpServerTool(Name = "business_rule"), Description("Throws a business rule.")]
        public static string BusinessRule() => throw new BusinessRuleException("Deal is already closed");

        [McpServerTool(Name = "failed_service_result"), Description("Returns a failed service result.")]
        public static string FailedServiceResult() =>
            ServiceActionResult<string>.Failed(new ServiceActionError
            {
                ErrorType = ServiceActionErrorType.Validation,
                Message = "Name is required",
                PropertyName = "Name"
            }).GetResultOrThrow();

        [McpServerTool(Name = "caller"), Description("Reports the authenticated principal.")]
        public static string Caller(IHttpContextAccessor accessor)
        {
            var user = accessor.HttpContext!.User;
            return $"user={user.FindFirstValue(ClaimTypes.NameIdentifier)} " +
                   $"org={user.FindFirstValue(PermissionClaimsTransformation.BoundOrganizationClaimType)} " +
                   $"method={user.FindFirstValue(ClaimTypes.AuthenticationMethod)}";
        }

        [McpServerTool(Name = "crash"), Description("Throws unexpectedly.")]
        public static string Crash() => throw new InvalidOperationException("connection string Host=db;Password=hunter2");
    }

    private sealed class FakeCurrentUserService : ICurrentUserService
    {
        public Task<ServiceActionResult<CurrentUserItem>> GetAsync() =>
            Task.FromResult(ServiceActionResult<CurrentUserItem>.OK(new CurrentUserItem
            {
                Profile = new UserProfileItem { Id = "user-public-id", FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" },
                Roles = ["User"],
                Permissions = ["Test.Thing.View"],
            }));
    }

    /// <summary>Accepts the tokens it issued; the owner's "roles" are the permission keys asked for.</summary>
    private sealed class FakeTokenValidator : IPersonalAccessTokenValidator
    {
        public static readonly Guid ApplicationUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private readonly ConcurrentDictionary<string, string[]> issued = new();

        public string Issue(string[] permissions)
        {
            var token = PersonalAccessTokenFormat.Generate();
            issued[token] = permissions;
            return token;
        }

        public Task<PersonalAccessTokenValidationResult> ValidateAsync(string token) =>
            Task.FromResult(issued.TryGetValue(token, out var permissions)
                ? new PersonalAccessTokenValidationResult(new PersonalAccessTokenIdentity(
                    ApplicationUserId, "tester@example.com", permissions, "token-public-id", OrganizationId), null)
                : PersonalAccessTokenValidationResult.Fail("Unknown access token."));
    }

    /// <summary>Stands in for PermissionClaimsTransformation, which needs the database.</summary>
    private sealed class RolesAsPermissions : IClaimsTransformation
    {
        public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            if (principal.Identity is ClaimsIdentity identity && !identity.HasClaim(c => c.Type == PermissionClaimsTransformation.PermissionsLoadedClaimType))
            {
                foreach (var role in identity.FindAll(ClaimTypes.Role).ToList())
                {
                    identity.AddClaim(new Claim(PermissionClaimsTransformation.PermissionClaimType, role.Value));
                }
                identity.AddClaim(new Claim(PermissionClaimsTransformation.PermissionsLoadedClaimType, "true"));
            }
            return Task.FromResult(principal);
        }
    }

    private sealed class FixedOperationContext : IOperationContext
    {
        public Guid? UserId => McpServerTests.UserId;
        public Guid? PrimaryOrganizationId => OrganizationId;
        public IReadOnlySet<Guid> VisibleOrganizationIds { get; } = new HashSet<Guid> { OrganizationId };
        public string? IpAddress => null;
        public string? CorrelationId => "corr-1";
    }

    /// <summary>Authenticates every request that carries the header, with its permission claims.</summary>
    private sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string Scheme = "Test";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(PermissionsHeader, out var value))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = value.ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => new Claim(PermissionClaimsTransformation.PermissionClaimType, p))
                .Append(new Claim(ClaimTypes.Name, "tester"))
                .Append(new Claim(ClaimTypes.NameIdentifier, "tester-id"));
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme)));
        }
    }

    public sealed class CapturingScopeManager : IScopeManager
    {
        private readonly ConcurrentQueue<string> lines = new();
        public IReadOnlyList<string> Lines => lines.ToArray();
        public ILogProvider Provider => null!;
        public LogScope.LogLevel BaseLevel => LogScope.LogLevel.TRACE;
        public IScopeLog CreateLogger(string scope) => new Log(lines);
        public IScopeLog CreateLogger(string scope, LogScope.LogLevel levelOverride) => new Log(lines);

        private sealed class Log(ConcurrentQueue<string> lines) : IScopeLog
        {
            public string Name => "";
            public LogScope.LogLevel Level => LogScope.LogLevel.TRACE;
            public string Id => "id";
            public void Dispose() { }
            public void Line(LogScope.LogLevel level, string message) => lines.Enqueue(message);
            public void Line(string message) => lines.Enqueue(message);
            public IScopeLog Scope(LogScope.LogLevel level, string scope) => this;
            public IScopeLog Scope(string scope) => this;
        }
    }
}
