using System.IdentityModel.Tokens.Jwt;
using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Postgres;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Shared.Model.Core.Authentication;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Authentication;

/// <summary>Sign-in, refresh-token rotation and "Stay logged in" on the real Identity stack and database.</summary>
public class JwtAuthServiceTests : IClassFixture<PostgresDatabase>
{
    private const string Password = "Secret-1-secret";

    private static readonly JwtSettings Settings = new()
    {
        Secret = "Unit-Test-JWT-Secret-At-Least-32-Bytes-Long",
        Issuer = "DevCoreApp",
        Audience = "DevCoreApp.Client",
        AccessTokenExpirationMinutes = 15,
        RefreshTokenExpirationDays = 14
    };

    private readonly PostgresDatabase _pg;

    public JwtAuthServiceTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    private async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var services = _pg.CreateServices(s =>
        {
            s.AddDataProtection();
            s.AddAuthentication();
            s.ConfigurePostgresIdentityContext();
        });
        await using var scope = services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private Task<T> WithServiceAsync<T>(Func<JwtAuthService, Task<T>> action) => WithScopeAsync(sp => action(new JwtAuthService(
        new IScopeManagerMock(),
        sp.GetRequiredService<UserManager<ApplicationUser>>(),
        sp.GetRequiredService<SignInManager<ApplicationUser>>(),
        sp.GetRequiredService<IQueryRepositoryFactory>(),
        Options.Create(Settings))));

    private Task<ApplicationUser> CreateUserAsync(string email, AccountStatus status = AccountStatus.Active) => WithScopeAsync(async sp =>
    {
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, Status = status };
        var result = await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user, Password);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(e => e.Description)));
        return user;
    });

    private Task<JwtLoginResponse> LoginAsync(string email, string password, bool rememberMe = true) =>
        WithServiceAsync(async s => (await s.LoginAsync(new JwtLoginRequest { Email = email, Password = password, RememberMe = rememberMe }, "10.0.0.1", "tests")).Result!);

    private Task<JwtLoginResponse> RefreshAsync(string? refreshToken) =>
        WithServiceAsync(async s => (await s.RefreshAsync(refreshToken!, "10.0.0.1")).Result!);

    [Fact]
    public async Task LoginByEmailTest()
    {
        var email = NewEmail();
        var user = await CreateUserAsync(email);

        var response = await LoginAsync(email, Password);

        Assert.True(response.Succeeded, response.ErrorMessage);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);
        Assert.Equal(user.Id.ToString(), token.Subject);
        Assert.Equal(Settings.Issuer, token.Issuer);

        using var db = _pg.CreateContext();
        var stored = Assert.Single(db.RefreshTokens.Where(t => t.UserId == user.Id).ToList());
        Assert.NotEqual(response.RefreshToken, stored.TokenHash);
        Assert.True(stored.IsActive);
        Assert.True(Assert.Single(db.UserLoginHistories.Where(h => h.UserId == user.Id).ToList()).Success);
        Assert.NotNull(db.Users.Single(u => u.Id == user.Id).LastLoginAt);
    }

    [Fact]
    public async Task LoginWrongPasswordTest()
    {
        var email = NewEmail();
        var user = await CreateUserAsync(email);

        var response = await LoginAsync(email, "wrong1");

        Assert.False(response.Succeeded);
        Assert.Null(response.AccessToken);
        using var db = _pg.CreateContext();
        Assert.Empty(db.RefreshTokens.Where(t => t.UserId == user.Id).ToList());
        Assert.False(Assert.Single(db.UserLoginHistories.Where(h => h.UserId == user.Id).ToList()).Success);
    }

    [Fact]
    public async Task LoginUnknownUserTest()
    {
        var email = NewEmail();

        var response = await LoginAsync(email, Password);

        Assert.False(response.Succeeded);
    }

    [Fact]
    public async Task LoginInactiveAccountTest()
    {
        var email = NewEmail();
        await CreateUserAsync(email, AccountStatus.Inactive);

        var response = await LoginAsync(email, Password);

        Assert.False(response.Succeeded);
    }

    // Refresh rotates the pair; presenting the replaced token again is treated as theft.
    [Fact]
    public async Task RefreshRotatesAndDetectsReuseTest()
    {
        var email = NewEmail();
        var user = await CreateUserAsync(email);
        var login = await LoginAsync(email, Password);

        var refreshed = await RefreshAsync(login.RefreshToken);
        Assert.True(refreshed.Succeeded, refreshed.ErrorMessage);
        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);

        using (var db = _pg.CreateContext())
        {
            var tokens = db.RefreshTokens.Where(t => t.UserId == user.Id).ToList();
            Assert.Equal(2, tokens.Count);
            var old = tokens.Single(t => t.IsRevoked);
            Assert.Equal(tokens.Single(t => !t.IsRevoked).TokenHash, old.ReplacedByTokenHash);

            // Past the grace for two tabs refreshing at once (see RefreshReusedRightAfterRotationTest).
            old.RevokedAt = DateTime.UtcNow.AddMinutes(-1);
            db.SaveChanges();
        }

        var reused = await RefreshAsync(login.RefreshToken);
        Assert.False(reused.Succeeded);

        // Every session of the user ends, including the one the legitimate refresh created.
        var afterReuse = await RefreshAsync(refreshed.RefreshToken);
        Assert.False(afterReuse.Succeeded);
    }

    // Two tabs refresh with the same token at once: the second is refused, but no session ends.
    [Fact]
    public async Task RefreshReusedRightAfterRotationTest()
    {
        var email = NewEmail();
        await CreateUserAsync(email);
        var login = await LoginAsync(email, Password);

        var refreshed = await RefreshAsync(login.RefreshToken);
        Assert.True(refreshed.Succeeded, refreshed.ErrorMessage);

        var reused = await RefreshAsync(login.RefreshToken);
        Assert.False(reused.Succeeded);

        var next = await RefreshAsync(refreshed.RefreshToken);
        Assert.True(next.Succeeded, next.ErrorMessage);
    }

    // "Stay logged in" picks the refresh token's lifetime, and a refresh keeps it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefreshTokenLifetimeTest(bool rememberMe)
    {
        var email = NewEmail();
        var user = await CreateUserAsync(email);
        var expected = rememberMe ? TimeSpan.FromDays(Settings.RefreshTokenExpirationDays) : TimeSpan.FromHours(Settings.SessionRefreshTokenExpirationHours);

        var login = await LoginAsync(email, Password, rememberMe);
        Assert.True(login.Succeeded, login.ErrorMessage);
        using (var db = _pg.CreateContext())
        {
            var stored = Assert.Single(db.RefreshTokens.Where(t => t.UserId == user.Id).ToList());
            Assert.InRange(stored.ExpiresAt - DateTime.UtcNow, expected - TimeSpan.FromMinutes(1), expected);
        }

        var refreshed = await RefreshAsync(login.RefreshToken);
        Assert.True(refreshed.Succeeded, refreshed.ErrorMessage);
        using (var db = _pg.CreateContext())
        {
            var active = db.RefreshTokens.Where(t => t.UserId == user.Id).ToList().Single(t => t.IsActive);
            Assert.InRange(active.ExpiresAt - DateTime.UtcNow, expected - TimeSpan.FromMinutes(1), expected);
        }
    }

    [Fact]
    public async Task RefreshUnknownTokenTest()
    {
        var email = NewEmail();

        var response = await RefreshAsync("not-a-token");

        Assert.False(response.Succeeded);
    }

    [Fact]
    public async Task RevokeTest()
    {
        var email = NewEmail();
        await CreateUserAsync(email);
        var login = await LoginAsync(email, Password);

        Assert.True(await WithServiceAsync(async s => (await s.RevokeAsync(login.RefreshToken, null)).Result));
        Assert.False(await WithServiceAsync(async s => (await s.RevokeAsync(login.RefreshToken, null)).Result));
        Assert.False((await RefreshAsync(login.RefreshToken)).Succeeded);
    }
}
