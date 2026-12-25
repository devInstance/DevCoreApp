using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Postgres;
using DevInstance.DevCoreApp.Server.Services.Core;
using DevInstance.DevCoreApp.Server.Services.Core.Account;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Settings;
using DevInstance.DevCoreApp.Shared.Model.Core.Account;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Account;

/// <summary>First-run setup. Its own database, because it works only while there are no users.</summary>
public class OwnerSetupTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;

    public OwnerSetupTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    [Fact]
    public async Task Setup_needs_the_root_organization_and_gives_the_owner_all_of_it()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = _pg.CreateServices(s =>
        {
            s.AddDataProtection();
            s.AddAuthentication();
            s.AddMemoryCache();
            s.ConfigurePostgresIdentityContext();
        });
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<RoleManager<ApplicationRole>>().CreateAsync(new ApplicationRole(ApplicationRoles.Owner));
        var account = new AccountService(new IScopeManagerMock(), sp.GetRequiredService<ITimeProvider>(), sp.GetRequiredService<IQueryRepositoryFactory>(),
            Mock.Of<IAuthorizationContext>(), sp.GetRequiredService<UserManager<ApplicationUser>>(), sp.GetRequiredService<IUserStore<ApplicationUser>>(),
            Mock.Of<IEmailSender<ApplicationUser>>(), Mock.Of<IAccountLinkBuilder>(), Mock.Of<ISettingsService>());
        var input = new SetupOwnerParameters { FirstName = "O", LastName = "Wner", Email = "owner@example.test", Password = "Secret-1-secret" };

        // No parentless organization: refused before the account exists, so setup can be tried again.
        await using (var db = _pg.CreateContext())
        {
            await db.Organizations.ExecuteUpdateAsync(s => s.SetProperty(o => o.ParentId, o => o.Id), ct);
            await Assert.ThrowsAsync<BadRequestException>(() => account.SetupOwnerAsync(input));
            Assert.False(await db.Users.AnyAsync(ct));
            await db.Organizations.ExecuteUpdateAsync(s => s.SetProperty(o => o.ParentId, (Guid?)null), ct);
        }

        await account.SetupOwnerAsync(input);

        var world = await TwoOrganizations.CreateAsync(_pg);
        await using var check = _pg.CreateContext();
        var owner = await check.Users.SingleAsync(u => u.Email == input.Email, ct);
        var context = await new OrganizationContextResolver(sp.GetRequiredService<IQueryRepository>(), sp.GetRequiredService<IMemoryCache>(), new IScopeManagerMock()).ResolveAsync(owner.Id);
        Assert.Equal(_pg.RootOrganizationId, context.PrimaryOrganizationId);
        Assert.Equal(new HashSet<Guid> { _pg.RootOrganizationId, world.A, world.B }, context.VisibleOrganizationIds);
    }
}
