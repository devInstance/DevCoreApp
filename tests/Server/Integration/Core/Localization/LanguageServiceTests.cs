using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Services.Core.Localization;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.UserAdmin;
using DevInstance.DevCoreApp.Shared.Model.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.Localization;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Localization;

/// <summary>The saved language and the language of emails, with the real settings.</summary>
public class LanguageServiceTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;

    public LanguageServiceTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static ILanguageService Languages(IServiceProvider sp) => sp.GetRequiredService<ILanguageService>();

    [Fact]
    public async Task A_user_saves_a_supported_language_and_only_for_themselves()
    {
        var world = await AdminWorld.CreateAsync(_pg);

        await world.AsAsync(world.AdminA, async sp =>
        {
            Assert.Null((await Languages(sp).GetUserLanguageAsync()).Result);
            Assert.Equal("uk-UA", (await Languages(sp).SetUserLanguageAsync("UK-ua")).Result);
            await Assert.ThrowsAsync<BadRequestException>(() => Languages(sp).SetUserLanguageAsync("pl-PL"));
            await Assert.ThrowsAsync<BadRequestException>(() => Languages(sp).SetUserLanguageAsync("uk"));
            Assert.Equal("uk-UA", (await sp.GetRequiredService<ICurrentUserService>().GetAsync()).Result!.Language);
        });
        await world.AsAsync(world.AdminA, async sp => Assert.Equal("uk-UA", (await Languages(sp).GetUserLanguageAsync()).Result));
        await world.AsAsync(world.Owner, async sp => Assert.Null((await Languages(sp).GetUserLanguageAsync()).Result));

        // Later the product drops the language.
        await using var services = world.CreateServices(s => s.AddSingleton(new SupportedLanguages()));
        await using var scope = services.CreateAsyncScope();
        Assert.Equal("en-US", await Languages(scope.ServiceProvider).GetRecipientLanguageAsync(world.AdminA.ApplicationUserId));
    }

    [Fact]
    public async Task An_email_uses_the_recipients_language_then_that_of_the_page_then_English()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        await world.AsAsync(world.AdminA, sp => Languages(sp).SetUserLanguageAsync("en-US"));
        var rendered = new List<string?>();
        var templates = new Mock<IEmailTemplateService>();
        templates.Setup(t => t.RenderAsync(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<string?>()))
            .Callback((string _, Dictionary<string, string> _, string? language) => rendered.Add(language))
            .ReturnsAsync(new EmailTemplateResult("s", "c", false));

        async Task SendAsync(Guid userId, string? acceptLanguage)
        {
            var http = new HttpContextAccessor { HttpContext = acceptLanguage == null ? null : new DefaultHttpContext() };
            if (acceptLanguage != null)
                http.HttpContext!.Request.Headers.AcceptLanguage = acceptLanguage;
            await using var services = world.CreateServices(s => s.AddSingleton<IHttpContextAccessor>(http));
            await using var scope = services.CreateAsyncScope();
            await new IdentityEmailSender(Mock.Of<IBackgroundWorker>(), new ConfigurationBuilder().Build(), templates.Object, Languages(scope.ServiceProvider))
                .SendPasswordResetLinkAsync(new() { Id = userId }, "a@example.test", "link");
        }

        await SendAsync(world.AdminA.ApplicationUserId, "uk-UA");       // saved English
        await SendAsync(world.Owner.ApplicationUserId, "uk-UA");
        await SendAsync(world.Owner.ApplicationUserId, "de, uk;q=0.8, en;q=0.9");
        await SendAsync(world.Owner.ApplicationUserId, null);

        Assert.Equal(["en-US", "uk-UA", "en-US", "en-US"], rendered);
    }

    [Fact]
    public async Task The_language_of_an_invitation_becomes_the_new_users()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        UserProfileItem NewUser() => new() { Email = $"{Guid.NewGuid():N}@example.test", FirstName = "New", LastName = "User", MiddleName = "" };
        async Task<Guid> AccountOf(string publicId)
        {
            await using var db = _pg.CreateContext();
            return (await db.UserProfiles.SingleAsync(p => p.PublicId == publicId, Ct)).ApplicationUserId;
        }

        await world.AsAsync(world.AdminA, async sp =>
        {
            var users = sp.GetRequiredService<IUserProfileService>();
            var invited = (await users.CreateUserAsync(NewUser(), ApplicationRoles.Employee, null, "uk-UA")).Result!;
            Assert.Equal("uk-UA", await Languages(sp).GetRecipientLanguageAsync(await AccountOf(invited.Id)));

            var plain = (await users.CreateUserAsync(NewUser(), ApplicationRoles.Employee, null)).Result!;
            Assert.Equal("en-US", await Languages(sp).GetRecipientLanguageAsync(await AccountOf(plain.Id)));

            // Refused before anything is created.
            var refused = NewUser();
            await Assert.ThrowsAsync<BadRequestException>(() => users.CreateUserAsync(refused, ApplicationRoles.Employee, null, "pl-PL"));
            await using var db = _pg.CreateContext();
            Assert.False(await db.Users.AnyAsync(u => u.Email == refused.Email, Ct));
        });
    }
}
