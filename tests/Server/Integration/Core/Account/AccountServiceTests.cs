using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Postgres;
using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core;
using DevInstance.DevCoreApp.Server.Services.Core.Account;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks.Handlers;
using DevInstance.DevCoreApp.Server.Services.Core.Email;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;
using DevInstance.DevCoreApp.Server.Services.Core.Seeding;
using DevInstance.DevCoreApp.Server.Services.Core.Settings;
using DevInstance.DevCoreApp.Shared.Model.Core.Account;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using DevInstance.DevCoreApp.Server.Services.Core.Localization;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Account;

/// <summary>Registration, owner setup and the password reset email, with the real Identity stack, settings and worker.</summary>
public class AccountServiceTests : IClassFixture<PostgresDatabase>
{
    private const string Password = "Secret-1-secret";

    private readonly PostgresDatabase _pg;

    public AccountServiceTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    private ServiceProvider CreateServices(IEmailSenderService? email = null) => _pg.CreateServices(s =>
    {
        s.AddDataProtection();
        s.AddAuthentication();
        s.AddMemoryCache();
        s.ConfigurePostgresIdentityContext();
        if (email != null)
            s.AddScoped(_ => email);
    });

    private static SettingsService Settings(IServiceProvider sp) => new(
        new IScopeManagerMock(), sp.GetRequiredService<IQueryRepositoryFactory>(), sp.GetRequiredService<IOperationContext>(),
        new HttpContextAccessor(), sp.GetRequiredService<UserManager<ApplicationUser>>(), sp.GetRequiredService<IMemoryCache>());

    private static AccountService Account(IServiceProvider sp, IEmailSender<ApplicationUser>? email = null)
    {
        var links = new Mock<IAccountLinkBuilder>();
        links.Setup(l => l.TryBuildBase()).Returns("https://example.test");
        return new AccountService(new IScopeManagerMock(), sp.GetRequiredService<ITimeProvider>(), sp.GetRequiredService<IQueryRepositoryFactory>(),
            Mock.Of<IAuthorizationContext>(), sp.GetRequiredService<UserManager<ApplicationUser>>(), sp.GetRequiredService<IUserStore<ApplicationUser>>(),
            email ?? Mock.Of<IEmailSender<ApplicationUser>>(), links.Object, Settings(sp));
    }

    [Fact]
    public async Task Registration_is_closed_until_the_system_setting_opens_it()
    {
        await using (var db = _pg.CreateContext())
            await new SettingsDataSeeder(db).SeedAsync(Ct);
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        TwoOrganizations.ActIn(sp, _pg.RootOrganizationId);
        var input = new RegisterParameters { Email = NewEmail(), Password = Password, ConfirmPassword = Password };
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();

        // An organization's own value must not open it.
        await Settings(sp).SetAsync(AccountSettings.Category, AccountSettings.OpenRegistration, true, null, _pg.RootOrganizationId, null);
        Assert.False((await Account(sp).IsRegistrationEnabledAsync()).Result);
        await Assert.ThrowsAsync<ForbiddenException>(() => Account(sp).RegisterAsync(input));
        Assert.Null(await users.FindByEmailAsync(input.Email));

        await Settings(sp).SetAsync(AccountSettings.Category, AccountSettings.OpenRegistration, true, null, null, null);
        Assert.True((await Account(sp).IsRegistrationEnabledAsync()).Result);
        await Account(sp).RegisterAsync(input);

        // Registered, but in no organization: nothing to see.
        var user = await users.FindByEmailAsync(input.Email);
        var context = await new OrganizationContextResolver(sp.GetRequiredService<IQueryRepository>(), sp.GetRequiredService<IMemoryCache>(), new IScopeManagerMock()).ResolveAsync(user!.Id);
        Assert.Null(context.PrimaryOrganizationId);
        Assert.Empty(context.VisibleOrganizationIds);
    }

    [Fact]
    public async Task An_owner_without_an_organization_gets_the_root_one_at_startup()
    {
        await using var services = CreateServices();
        Guid lostOwner, placedOwner, other;
        var world = await TwoOrganizations.CreateAsync(_pg);
        await using (var scope = services.CreateAsyncScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            if (!await roles.RoleExistsAsync(ApplicationRoles.Owner))
                Assert.True((await roles.CreateAsync(new ApplicationRole(ApplicationRoles.Owner))).Succeeded);
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            async Task<ApplicationUser> AddAsync()
            {
                var user = new ApplicationUser { UserName = NewEmail(), EmailConfirmed = true };
                user.Email = user.UserName;
                Assert.True((await users.CreateAsync(user, Password)).Succeeded);
                return user;
            }
            var lost = await AddAsync();
            Assert.True((await users.AddToRoleAsync(lost, ApplicationRoles.Owner)).Succeeded);
            var placed = await users.FindByIdAsync(world.UserA.ApplicationUserId.ToString());
            Assert.True((await users.AddToRoleAsync(placed!, ApplicationRoles.Owner)).Succeeded);
            (lostOwner, placedOwner, other) = (lost.Id, placed!.Id, (await AddAsync()).Id);
        }

        for (var run = 0; run < 2; run++) // every startup runs it
        {
            await using var db = _pg.CreateContext();
            await new OwnerOrganizationSeeder(db).SeedAsync(Ct);
        }

        await using var check = _pg.CreateContext();
        var repaired = await check.UserOrganizations.SingleAsync(u => u.UserId == lostOwner, Ct);
        Assert.Equal((_pg.RootOrganizationId, OrganizationAccessScope.WithChildren, true), (repaired.OrganizationId, repaired.Scope, repaired.IsPrimary));
        Assert.Equal(_pg.RootOrganizationId, (await check.Users.SingleAsync(u => u.Id == lostOwner, Ct)).PrimaryOrganizationId);
        Assert.Equal(world.A, (await check.UserOrganizations.SingleAsync(u => u.UserId == placedOwner, Ct)).OrganizationId);
        Assert.False(await check.UserOrganizations.AnyAsync(u => u.UserId == other, Ct));
    }

    [Fact]
    public async Task A_password_reset_email_is_sent_for_a_user_outside_the_root_organization()
    {
        var world = await TwoOrganizations.CreateAsync(_pg);
        var email = new Mock<IEmailSenderService>();
        var sent = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        email.Setup(e => e.SendAsync(It.IsAny<EmailRequest>())).ReturnsAsync((EmailRequest m) =>
        {
            sent.TrySetResult(m.To.Single().Address);
            return new EmailSendResult { Success = true };
        });
        await using var services = CreateServices(email.Object);
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var taskWorker = new BackgroundTaskWorker(scopes, new IScopeManagerMock(),
            Options.Create(new BackgroundTaskSettings { PollingIntervalSeconds = 1 }), [new SendEmailTaskHandler(new IScopeManagerMock())]);
        var templates = new Mock<IEmailTemplateService>();
        templates.Setup(t => t.RenderAsync(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<string?>()))
            .ReturnsAsync(new EmailTemplateResult("Reset", "link", true));
        var identityEmail = new IdentityEmailSender(new BackgroundWorker(scopes, taskWorker, new IScopeManagerMock()),
            new ConfigurationBuilder().Build(), templates.Object, Mock.Of<ILanguageService>());

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var running = taskWorker.ExecuteAsync(stop.Token);
        await using (var scope = services.CreateAsyncScope()) // anonymous: no user, no organization
            await Account(scope.ServiceProvider, identityEmail).SendPasswordResetLinkAsync(new ForgotPasswordParameters { Email = world.UserB.Email });

        Assert.Equal(world.UserB.Email, await sent.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        await stop.CancelAsync();
        try { await running; } catch (OperationCanceledException) { }
    }
}
