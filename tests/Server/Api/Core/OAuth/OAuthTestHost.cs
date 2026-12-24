#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Api.Core.Identity;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp;
using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Postgres.Data;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Common.Tools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using ModelContextProtocol.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace DevInstance.DevCoreApp.Server.Tests.Core.OAuth;

/// <summary>
/// The MCP endpoint with its OAuth authorization server, in a test server wired the way
/// <c>Program.cs</c> wires it: real services, Identity stores, the claims transformation and the
/// organization filter over one in-memory database. Alice is primary in A and also in B; she holds
/// the role that grants nothing special (whoami needs no permission).
/// </summary>
internal sealed class OAuthTestHost : IAsyncDisposable
{
    public const string Issuer = "https://app.example.com";
    public const string Resource = Issuer + "/mcp";
    public const string Callback = "https://claude.ai/api/mcp/auth_callback";

    // RFC 7636 appendix B.
    public const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    public const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    public static readonly Guid OrgA = Guid.NewGuid();
    public static readonly Guid OrgB = Guid.NewGuid();
    public static readonly string OrgAPublic = IdGenerator.New();
    public static readonly string OrgBPublic = IdGenerator.New();

    public required WebApplication App { get; init; }
    public required HttpClient Http { get; init; }
    public required Microsoft.EntityFrameworkCore.DbContextOptions Options { get; init; }
    public required UserProfile Alice { get; init; }
    public required ITimeProvider Time { get; init; }

    public TestDbContext Db() => new(Options, new TestOperationContext());

    public static async Task<OAuthTestHost> StartAsync(Dictionary<string, string?>? configuration = null, bool oauth = true)
    {
        var options = TestRepositoryFactory.NewDatabase();
        var time = TimerProviderMock.CreateTimerProvider();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var config = new Dictionary<string, string?>
        {
            ["Mcp:Enabled"] = "true",
            ["Mcp:OAuth:Enabled"] = oauth ? "true" : "false",
            ["Mcp:OAuth:Issuer"] = Issuer,
        };
        foreach (var (key, value) in configuration ?? new())
        {
            config[key] = value;
        }
        builder.Configuration.AddInMemoryCollection(config);

        var services = builder.Services;
        services.AddSingleton<IScopeManager>(new IScopeManagerMock());
        services.AddSingleton(time);
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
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
        // [BlazorService] registrations, as AddBlazorServices makes them.
        services.AddScoped<IOAuthClientRegistrationService, OAuthClientRegistrationService>();
        services.AddScoped<IOAuthAuthorizationService, OAuthAuthorizationService>();
        services.AddScoped<IOAuthTokenService, OAuthTokenService>();
        services.AddScoped<IOAuthAccessTokenValidator, OAuthAccessTokenValidator>();
        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddCors();

        services.AddMcpTools<ProbeTools>();
        services.AddCoreMcpServer(builder.Configuration);

        var app = builder.Build();
        app.UseRouting();
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapCoreMcpServer();
        await app.StartAsync();

        var host = new OAuthTestHost
        {
            App = app, Http = app.GetTestClient(), Options = options, Time = time,
            Alice = new UserProfile
            {
                Id = Guid.NewGuid(), PublicId = IdGenerator.New(), ApplicationUserId = Guid.NewGuid(),
                FirstName = "Alice", LastName = "Test", Email = "alice@example.com", MiddleName = "", PhoneNumber = ""
            }
        };
        await host.SeedAsync();
        return host;
    }

    private async Task SeedAsync()
    {
        await using var db = Db();
        db.Organizations.AddRange(
            new Organization { Id = OrgA, PublicId = OrgAPublic, Name = "A", Code = "A", Path = "/a", Type = "Root" },
            new Organization { Id = OrgB, PublicId = OrgBPublic, Name = "B", Code = "B", Path = "/b", Type = "Root" });
        db.Users.Add(new ApplicationUser
        {
            Id = Alice.ApplicationUserId, UserName = Alice.Email, NormalizedUserName = Alice.Email.ToUpperInvariant(),
            Email = Alice.Email, NormalizedEmail = Alice.Email.ToUpperInvariant(), EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString(), LockoutEnabled = true
        });
        db.UserProfiles.Add(Alice);
        db.UserOrganizations.AddRange(
            new UserOrganization { Id = Guid.NewGuid(), UserId = Alice.ApplicationUserId, OrganizationId = OrgA, Scope = OrganizationAccessScope.WithChildren, IsPrimary = true },
            new UserOrganization { Id = Guid.NewGuid(), UserId = Alice.ApplicationUserId, OrganizationId = OrgB, Scope = OrganizationAccessScope.Self });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Approves a pending request as Alice signed in to the web app — what the consent page's
    /// <c>approve</c> call does. Returns the redirect URL carrying the code.
    /// </summary>
    public async Task<string> ApproveAsAliceAsync(string requestId, string organizationPublicId)
    {
        var operation = new TestOperationContext { PrimaryOrganizationId = OrgA, VisibleOrganizationIds = new HashSet<Guid> { OrgA, OrgB } };
        var auth = new Mock<IAuthorizationContext>();
        auth.Setup(a => a.CurrentProfile).Returns(Alice);
        var service = new OAuthAuthorizationService(new IScopeManagerMock(), Time, new TestRepositoryFactory(Options, operation),
            auth.Object, operation, App.Services.GetRequiredService<IOptions<OAuthServerSettings>>());
        var result = await service.ApproveAsync(requestId, new OAuthConsentApproval { OrganizationId = organizationPublicId });
        return result.Result!.RedirectUrl;
    }

    public static string? QueryValue(string url, string name)
    {
        var query = new Uri(url, UriKind.RelativeOrAbsolute).IsAbsoluteUri ? new Uri(url).Query : url[(url.IndexOf('?') + 1)..];
        return query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Where(pair => Uri.UnescapeDataString(pair[0]) == name)
            .Select(pair => pair.Length > 1 ? Uri.UnescapeDataString(pair[1].Replace('+', ' ')) : "")
            .FirstOrDefault();
    }

    public async ValueTask DisposeAsync() => await App.DisposeAsync();
}
