#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Api.Core.Controllers;
using DevInstance.DevCoreApp.Server.Api.Core.Identity;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp;
using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Postgres.Data;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Common.Tools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Mcp;

/// <summary>
/// The MCP endpoint with nothing in the request path faked (#1201): the real personal-access-token
/// handler and validator, ASP.NET Identity stores, the permission claims transformation, the HTTP
/// operation context and the organization query filter, over one in-memory database. Covers what
/// <see cref="McpServerTests"/> (fake validator) and <c>PersonalAccessTokenTests</c> (validator
/// alone) cannot: that a token's state decides the HTTP answer, that permissions come from the
/// owner's roles, and that a token never reaches data outside its organization.
/// </summary>
public class McpIntegrationTests
{
    private const string ToolPermission = "Test.Isolation.View";

    // Org A has a sub-organization A1; B is unrelated. Alice is primary in A (with children) and also
    // a member of B — exactly the user whose token must not wander. Bob is only in B.
    private static readonly Guid OrgA = Guid.NewGuid();
    private static readonly Guid OrgA1 = Guid.NewGuid();
    private static readonly Guid OrgB = Guid.NewGuid();

    private sealed class World : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required HttpClient Http { get; init; }
        public required Microsoft.EntityFrameworkCore.DbContextOptions Options { get; init; }
        public required UserProfile Alice { get; init; }
        public required UserProfile Bob { get; init; }
        public ITimeProvider Time { get; } = TimerProviderMock.CreateTimerProvider();

        public TestDbContext Db() => new(Options, new TestOperationContext());

        /// <summary>Issues a token the way the profile page does: for the owner, in the given organization.</summary>
        public async Task<PersonalAccessTokenCreateResult> IssueAsync(UserProfile owner, Guid organization, string name)
        {
            var operation = new TestOperationContext();
            operation.ScopeTo(organization);
            var auth = new Mock<IAuthorizationContext>();
            auth.Setup(a => a.CurrentProfile).Returns(owner);
            var service = new PersonalAccessTokenService(new IScopeManagerMock(), Time,
                new TestRepositoryFactory(Options, operation), auth.Object, operation);
            return (await service.CreateMyTokenAsync(new PersonalAccessTokenCreateRequest { Name = name })).Result!;
        }

        public Task<McpClient> ConnectAsync(string token)
        {
            var transport = new HttpClientTransport(new HttpClientTransportOptions
            {
                Endpoint = new Uri(Http.BaseAddress!, "mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + token },
            }, Http, null, ownsHttpClient: false);
            return McpClient.CreateAsync(transport);
        }

        public async ValueTask DisposeAsync() => await App.DisposeAsync();
    }

    private static async Task<World> StartAsync()
    {
        var options = TestRepositoryFactory.NewDatabase();
        var time = TimerProviderMock.CreateTimerProvider();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mcp:Enabled"] = "true",
            // appsettings.json (copied to the test output) enables OAuth; this host registers none of its services.
            ["Mcp:OAuth:Enabled"] = "false",
        });
        var services = builder.Services;
        services.AddSingleton<IScopeManager>(new IScopeManagerMock());
        services.AddSingleton(time);
        services.AddHttpContextAccessor();
        services.AddMemoryCache();

        // The request's data access, as Program.cs wires it: the context reads its organizations
        // from the HTTP operation context, which reads them from the transformed principal.
        services.AddScoped<IOperationContext, HttpOperationContext>();
        services.AddScoped<ApplicationDbContext>(sp => new TestDbContext(options, sp.GetRequiredService<IOperationContext>()));
        services.AddScoped<IQueryRepository>(sp => new CoreQueryRepository(sp.GetRequiredService<IScopeManager>(), time, sp.GetRequiredService<ApplicationDbContext>()));
        services.AddScoped<IQueryRepositoryFactory>(sp => new TestRepositoryFactory(options, sp.GetRequiredService<IOperationContext>()));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddScoped<IAuthorizationContext, AuthorizationContext>();
        services.AddScoped<IOrganizationContextResolver, OrganizationContextResolver>();
        services.AddScoped<IClaimsTransformation, PermissionClaimsTransformation>();
        services.AddScoped<ITokenOwnerVerifier, TokenOwnerVerifier>();
        services.AddScoped<IPersonalAccessTokenValidator, PersonalAccessTokenValidator>();
        services.AddScoped<IPersonalAccessTokenService>(sp => new PersonalAccessTokenService(
            sp.GetRequiredService<IScopeManager>(), time, sp.GetRequiredService<IQueryRepositoryFactory>(),
            sp.GetRequiredService<IAuthorizationContext>(), sp.GetRequiredService<IOperationContext>()));
        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();

        services.AddMcpTools<IsolationProbeTools>();
        services.AddCoreMcpServer(builder.Configuration);

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapCoreMcpServer();
        await app.StartAsync();

        var world = new World
        {
            App = app, Http = app.GetTestClient(), Options = options,
            Alice = Profile("Alice"), Bob = Profile("Bob")
        };
        await SeedAsync(world);
        return world;
    }

    private static UserProfile Profile(string first) => new()
    {
        Id = Guid.NewGuid(), PublicId = IdGenerator.New(), ApplicationUserId = Guid.NewGuid(),
        FirstName = first, LastName = "Test", Email = $"{first.ToLowerInvariant()}@example.com", MiddleName = "", PhoneNumber = ""
    };

    private static async Task SeedAsync(World world)
    {
        await using var db = world.Db();
        db.Organizations.AddRange(
            new Organization { Id = OrgA, PublicId = IdGenerator.New(), Name = "A", Code = "A", Path = "/a", Type = "Root" },
            new Organization { Id = OrgA1, PublicId = IdGenerator.New(), Name = "A1", Code = "A1", Path = "/a/a1", Type = "Office", ParentId = OrgA },
            new Organization { Id = OrgB, PublicId = IdGenerator.New(), Name = "B", Code = "B", Path = "/b", Type = "Root" });

        var reader = new ApplicationRole { Id = Guid.NewGuid(), Name = "Reader", NormalizedName = "READER" };
        var permission = new Permission { Id = Guid.NewGuid(), Module = "Test", Entity = "Isolation", Action = "View", Key = ToolPermission };
        db.Roles.Add(reader);
        db.Permissions.Add(permission);
        db.RolePermissions.Add(new RolePermission { RoleId = reader.Id, PermissionId = permission.Id });

        foreach (var profile in new[] { world.Alice, world.Bob })
        {
            db.Users.Add(new ApplicationUser
            {
                Id = profile.ApplicationUserId, UserName = profile.Email, NormalizedUserName = profile.Email.ToUpperInvariant(),
                Email = profile.Email, NormalizedEmail = profile.Email.ToUpperInvariant(), EmailConfirmed = true,
                SecurityStamp = Guid.NewGuid().ToString(), LockoutEnabled = true
            });
            db.UserProfiles.Add(profile);
        }
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = world.Alice.ApplicationUserId, RoleId = reader.Id });

        db.UserOrganizations.AddRange(
            new UserOrganization { Id = Guid.NewGuid(), UserId = world.Alice.ApplicationUserId, OrganizationId = OrgA, Scope = OrganizationAccessScope.WithChildren, IsPrimary = true },
            new UserOrganization { Id = Guid.NewGuid(), UserId = world.Alice.ApplicationUserId, OrganizationId = OrgB, Scope = OrganizationAccessScope.Self },
            new UserOrganization { Id = Guid.NewGuid(), UserId = world.Bob.ApplicationUserId, OrganizationId = OrgB, Scope = OrganizationAccessScope.Self, IsPrimary = true });
        await db.SaveChangesAsync();
    }

    private static string Text(CallToolResult result) =>
        string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));

    private static async Task<JsonElement> CallAsync(McpClient client, string tool, Dictionary<string, object?>? args = null)
    {
        var result = await client.CallToolAsync(tool, args ?? new());
        Assert.True(result.IsError != true, Text(result));
        return JsonDocument.Parse(Text(result)).RootElement;
    }

    private static HttpRequestMessage ListTools(string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "mcp")
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return request;
    }

    // ---------- Token authentication over HTTP ----------

    [Fact]
    public async Task a_valid_token_opens_the_endpoint_as_its_owner()
    {
        await using var world = await StartAsync();
        var token = await world.IssueAsync(world.Alice, OrgA, "Claude Code");

        await using var client = await world.ConnectAsync(token.PlainTextToken);
        var scope = await CallAsync(client, "probe_scope");

        Assert.Equal(world.Alice.Id.ToString(), scope.GetProperty("userProfileId").GetString());
        // LastUsedAt is written with ExecuteUpdate, which the in-memory provider does not run (the
        // validator swallows that by design); it is not asserted here.
    }

    [Fact]
    public async Task revoked_and_expired_tokens_are_401_with_an_invalid_token_challenge()
    {
        await using var world = await StartAsync();
        var revoked = await world.IssueAsync(world.Alice, OrgA, "revoked");
        var expired = await world.IssueAsync(world.Alice, OrgA, "expired");
        await using (var db = world.Db())
        {
            var rows = await db.PersonalAccessTokens.IgnoreQueryFilters().ToListAsync();
            rows.Single(t => t.PublicId == revoked.Token.Id).RevokedAt = world.Time.CurrentTime.AddMinutes(-1);
            rows.Single(t => t.PublicId == expired.Token.Id).ExpiresAt = world.Time.CurrentTime;
            await db.SaveChangesAsync();
        }

        foreach (var token in new[] { revoked.PlainTextToken, expired.PlainTextToken, "pat_" + new string('x', 43) })
        {
            using var response = await world.Http.SendAsync(ListTools(token));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Contains("invalid_token", response.Headers.WwwAuthenticate.ToString());
        }
    }

    [Fact]
    public async Task tools_are_listed_by_the_owners_role_permissions()
    {
        await using var world = await StartAsync();
        var alice = await world.IssueAsync(world.Alice, OrgA, "alice");
        var bob = await world.IssueAsync(world.Bob, OrgB, "bob");

        await using var aliceClient = await world.ConnectAsync(alice.PlainTextToken);
        await using var bobClient = await world.ConnectAsync(bob.PlainTextToken);
        var aliceTools = (await aliceClient.ListToolsAsync()).Select(t => t.Name).ToList();
        var bobTools = (await bobClient.ListToolsAsync()).Select(t => t.Name).ToList();

        Assert.Contains("whoami", aliceTools);
        Assert.Contains("probe_gated", aliceTools);
        Assert.Contains("probe_scope", bobTools);
        Assert.DoesNotContain("probe_gated", bobTools);
        // The SDK refuses an unauthorized call before any tool filter runs: as a protocol error.
        await Assert.ThrowsAsync<ModelContextProtocol.McpProtocolException>(() =>
            bobClient.CallToolAsync("probe_gated", new Dictionary<string, object?>()).AsTask());
    }

    // ---------- Organization isolation ----------

    [Fact]
    public async Task a_token_sees_only_its_own_organization_and_its_sub_organizations()
    {
        await using var world = await StartAsync();
        var inA = await world.IssueAsync(world.Alice, OrgA, "token in A");
        var inB = await world.IssueAsync(world.Alice, OrgB, "token in B");
        await world.IssueAsync(world.Bob, OrgB, "Bob's token");

        await using var clientA = await world.ConnectAsync(inA.PlainTextToken);
        var scopeA = await CallAsync(clientA, "probe_scope");
        Assert.Equal(OrgA.ToString(), scopeA.GetProperty("primaryOrganizationId").GetString());
        Assert.Equal(new[] { OrgA, OrgA1 }.Select(g => g.ToString()).OrderBy(x => x),
            scopeA.GetProperty("visibleOrganizationIds").EnumerateArray().Select(e => e.GetString()).OrderBy(x => x));
        // An organization-scoped table read through a real service: Alice owns a token in B too, and
        // the token bound to A must not see it.
        Assert.Equal(new[] { "token in A" }, (await CallAsync(clientA, "probe_list_my_tokens")).EnumerateArray().Select(e => e.GetString()));

        await using var clientB = await world.ConnectAsync(inB.PlainTextToken);
        Assert.Equal(new[] { "token in B" }, (await CallAsync(clientB, "probe_list_my_tokens")).EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(new[] { OrgB.ToString() },
            (await CallAsync(clientB, "probe_scope")).GetProperty("visibleOrganizationIds").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task what_a_token_writes_lands_in_its_own_organization()
    {
        await using var world = await StartAsync();
        var inB = await world.IssueAsync(world.Alice, OrgB, "token in B");   // B is not Alice's primary

        await using var client = await world.ConnectAsync(inB.PlainTextToken);
        await CallAsync(client, "probe_issue_token", new() { ["name"] = "made over MCP" });

        await using var db = world.Db();
        var made = await db.PersonalAccessTokens.IgnoreQueryFilters().SingleAsync(t => t.Name == "made over MCP");
        Assert.Equal(OrgB, made.OrganizationId);
    }

    [Fact]
    public async Task a_token_stops_working_when_its_owner_leaves_its_organization()
    {
        await using var world = await StartAsync();
        var inB = await world.IssueAsync(world.Alice, OrgB, "token in B");
        await using (var db = world.Db())
        {
            db.UserOrganizations.Remove(await db.UserOrganizations.SingleAsync(u => u.UserId == world.Alice.ApplicationUserId && u.OrganizationId == OrgB));
            await db.SaveChangesAsync();
        }

        using var response = await world.Http.SendAsync(ListTools(inB.PlainTextToken));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>Probes over real services; no CRM involved, so this travels with Core.</summary>
    [McpServerToolType]
    [Authorize]
    public sealed class IsolationProbeTools
    {
        public sealed record Scope(string? UserProfileId, string? PrimaryOrganizationId, IReadOnlyList<string> VisibleOrganizationIds);

        [McpServerTool(Name = "probe_scope", ReadOnly = true), Description("Test: the request's operation context.")]
        public static Scope ProbeScope(IOperationContext operation) =>
            new(operation.UserId?.ToString(), operation.PrimaryOrganizationId?.ToString(),
                operation.VisibleOrganizationIds.Select(g => g.ToString()).ToList());

        [McpServerTool(Name = "probe_list_my_tokens", ReadOnly = true), Description("Test: the caller's tokens.")]
        public static async Task<IReadOnlyList<string>> ListMyTokensAsync(IPersonalAccessTokenService tokens) =>
            (await tokens.GetMyTokensAsync(50, 0)).GetResultOrThrow().Items.Select(t => t.Name).OrderBy(n => n).ToList();

        [McpServerTool(Name = "probe_issue_token"), Description("Test: issue a token.")]
        public static async Task<Issued> IssueAsync(IPersonalAccessTokenService tokens, [Description("Name.")] string name) =>
            new((await tokens.CreateMyTokenAsync(new PersonalAccessTokenCreateRequest { Name = name })).GetResultOrThrow().Token.Id);

        public sealed record Issued(string Id);

        [McpServerTool(Name = "probe_gated", ReadOnly = true), Description("Test: needs a permission.")]
        [Authorize(Policy = ToolPermission)]
        public static string Gated() => "ok";
    }
}
