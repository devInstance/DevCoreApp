using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Postgres;
using DevInstance.DevCoreApp.Server.Services.Core.Account;
using DevInstance.DevCoreApp.Server.Services.Core.ApiKeys;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.ImportExport;
using DevInstance.DevCoreApp.Server.Services.Core.ImportExport.Handlers;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;
using DevInstance.DevCoreApp.Server.Services.Core.Seeding;
using DevInstance.DevCoreApp.Server.Services.Core.UserAdmin;
using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;

using DevInstance.DevCoreApp.Shared.Model.Core.Localization;

namespace DevInstance.DevCoreApp.Integration.Tests.Infrastructure;

/// <summary>
/// <see cref="TwoOrganizations"/> with the seeded roles: an Admin of A, an Admin of B and an Owner of the root
/// organization with its children. <see cref="AsAsync{T}"/> runs the real services with the claims, permissions
/// and organizations that the user gets from the database.
/// </summary>
public sealed class AdminWorld
{
    public const string Link = "https://example.test/invite";

    private readonly PostgresDatabase pg;
    private byte[] stored = [];

    private AdminWorld(PostgresDatabase pg, TwoOrganizations organizations)
    {
        this.pg = pg;
        Organizations = organizations;
    }

    public TwoOrganizations Organizations { get; }
    public Guid A => Organizations.A;
    public Guid B => Organizations.B;
    public string IdA => TwoOrganizations.PublicId(A);
    public string IdB => TwoOrganizations.PublicId(B);
    public string IdRoot { get; private set; } = null!;
    public UserProfile AdminA => Organizations.UserA;
    public UserProfile AdminB => Organizations.UserB;
    public UserProfile Owner { get; private set; } = null!;
    public List<BackgroundRequestItem> Submitted { get; } = [];

    public static async Task<AdminWorld> CreateAsync(PostgresDatabase pg)
    {
        var world = new AdminWorld(pg, await TwoOrganizations.CreateAsync(pg));
        await using var services = world.CreateServices();
        await using var scope = services.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        foreach (var role in ApplicationRoles.All)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new ApplicationRole(role));
        }
        await using (var db = pg.CreateContext())
        {
            await new PermissionSeeder(db, roles).SeedAsync();
            world.IdRoot = (await db.Organizations.FindAsync(pg.RootOrganizationId))!.PublicId;
        }

        await world.AddRoleAsync(world.AdminA, ApplicationRoles.Admin);
        await world.AddRoleAsync(world.AdminB, ApplicationRoles.Admin);
        world.Owner = await world.AddUserAsync("owner", ApplicationRoles.Owner, (pg.RootOrganizationId, OrganizationAccessScope.WithChildren));
        return world;
    }

    /// <summary>A user with a role and assignments; the first is primary.</summary>
    public async Task<UserProfile> AddUserAsync(string name, string? role, params (Guid Id, OrganizationAccessScope Scope)[] organizations)
    {
        var id = Guid.NewGuid();
        var profile = new UserProfile
        {
            Id = id, PublicId = TwoOrganizations.PublicId(id), ApplicationUserId = Guid.NewGuid(), FirstName = name, MiddleName = "", LastName = "Test",
            PhoneNumber = "", Email = $"{name}-{id:N}@example.test", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
        };
        await using (var db = pg.CreateContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = profile.ApplicationUserId, UserName = profile.Email, NormalizedUserName = profile.Email.ToUpperInvariant(),
                Email = profile.Email, NormalizedEmail = profile.Email.ToUpperInvariant(), SecurityStamp = Guid.NewGuid().ToString("N"),
                PrimaryOrganizationId = organizations.Length == 0 ? null : organizations[0].Id
            });
            db.UserProfiles.Add(profile);
            db.UserOrganizations.AddRange(organizations.Select((o, i) => new UserOrganization
            {
                Id = Guid.NewGuid(), UserId = profile.ApplicationUserId, OrganizationId = o.Id, Scope = o.Scope, IsPrimary = i == 0
            }));
            await db.SaveChangesAsync();
        }
        if (role != null)
            await AddRoleAsync(profile, role);
        return profile;
    }

    /// <summary>An organization below the parent, written directly to the database.</summary>
    public async Task<Guid> AddChildAsync(Guid parentId)
    {
        await using var db = pg.CreateContext();
        var parent = (await db.Organizations.FindAsync(parentId))!;
        var id = Guid.NewGuid();
        var code = TwoOrganizations.PublicId(id);
        db.Organizations.Add(new Organization
        {
            Id = id, PublicId = code, Name = code, Code = code, Type = "Family", ParentId = parentId, Level = parent.Level + 1,
            Path = $"{parent.Path}/{code}", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return id;
    }

    /// <summary>Runs one request of the user: a new scope, signed in from the database.</summary>
    public async Task<T> AsAsync<T>(UserProfile user, Func<IServiceProvider, Task<T>> action)
    {
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var organizations = await sp.GetRequiredService<IOrganizationContextResolver>().ResolveAsync(user.ApplicationUserId);
        var context = sp.GetRequiredService<BackgroundOperationContext>();
        context.PrimaryOrganizationId = organizations.PrimaryOrganizationId;
        context.SetVisibleOrganizationIds(organizations.VisibleOrganizationIds);
        await sp.GetRequiredService<IBackgroundUserSession>().ActAsAsync(user.Id);
        return await action(sp);
    }

    public Task AsAsync(UserProfile user, Func<IServiceProvider, Task> action) =>
        AsAsync(user, async sp => { await action(sp); return true; });

    public ServiceProvider CreateServices(Action<IServiceCollection>? configure = null) => pg.CreateServices(s =>
    {
        s.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        s.AddSingleton(new SupportedLanguages(["en-US", "uk-UA"]));
        s.AddDataProtection();
        s.AddAuthentication();
        s.ConfigurePostgresIdentityContext();
        s.AddAppIdentity();
        s.AddBlazorServices(typeof(UserProfileService).Assembly);
        s.AddScoped<IApiKeyPermissionSnapshotService, ApiKeyPermissionSnapshotService>();

        var worker = new Mock<IBackgroundWorker>();
        worker.Setup(w => w.Submit(It.IsAny<BackgroundRequestItem>())).Callback<BackgroundRequestItem>(Submitted.Add);
        worker.Setup(w => w.SubmitAsync(It.IsAny<BackgroundRequestItem>())).Callback<BackgroundRequestItem>(Submitted.Add).Returns(Task.CompletedTask);
        s.AddSingleton(worker.Object);

        var templates = new Mock<IEmailTemplateService>();
        templates.Setup(t => t.RenderAsync(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<string?>()))
            .ReturnsAsync(new EmailTemplateResult("s", "c", false));
        s.AddSingleton(templates.Object);

        var links = new Mock<IAccountLinkBuilder>();
        links.Setup(l => l.BuildInvitationLink(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Link);
        s.AddSingleton(links.Object);

        // The user import, with its files in memory.
        s.AddScoped<IImportHandler, UserProfileImportHandler>();
        var storage = new Mock<IFileStorageProvider>();
        storage.Setup(f => f.Name).Returns("Test");
        storage.Setup(f => f.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Stream content, string _, string _, CancellationToken _) =>
            {
                using var copy = new MemoryStream();
                content.CopyTo(copy);
                stored = copy.ToArray();
                return new FileUploadResult { Success = true, StoragePath = "a/b", SizeBytes = stored.Length };
            });
        storage.Setup(f => f.DownloadAsync("a/b", It.IsAny<CancellationToken>())).ReturnsAsync(() => new MemoryStream(stored));
        s.AddSingleton(storage.Object);
        configure?.Invoke(s);
    });

    private async Task AddRoleAsync(UserProfile profile, string role)
    {
        await using var db = pg.CreateContext();
        var roleId = db.Roles.Single(r => r.Name == role).Id;
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = profile.ApplicationUserId, RoleId = roleId });
        await db.SaveChangesAsync();
    }
}
