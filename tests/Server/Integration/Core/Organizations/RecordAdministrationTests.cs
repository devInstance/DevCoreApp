using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Core.Models.BackgroundTasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Webhooks;
using DevInstance.DevCoreApp.Server.Services.Core.ApiKeys;
using DevInstance.DevCoreApp.Server.Services.Core.AuditLogs;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks;
using DevInstance.DevCoreApp.Server.Services.Core.BackgroundTasks;
using DevInstance.DevCoreApp.Server.Services.Core.Email;
using DevInstance.DevCoreApp.Server.Services.Core.FeatureFlags;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;
using DevInstance.DevCoreApp.Server.Services.Core.Roles;
using DevInstance.DevCoreApp.Server.Services.Core.Settings;
using DevInstance.DevCoreApp.Server.Services.Core.Webhooks;
using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.ApiKeys;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.FeatureFlags;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using DevInstance.DevCoreApp.Shared.Model.Core.Roles;
using DevInstance.DevCoreApp.Shared.Model.Core.Settings;
using DevInstance.DevCoreApp.Shared.Model.Core.Webhooks;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Organizations;

/// <summary>
/// The records an administrator manages: one row of A, one of B and one of the installation itself in each
/// table. The administrator of A reaches the first, the Owner all three.
/// </summary>
public class RecordAdministrationTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;

    public RecordAdministrationTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task NotFound(Func<Task> action) => Assert.ThrowsAsync<RecordNotFoundException>(action);
    private static Task Forbidden(Func<Task> action) => Assert.ThrowsAsync<ForbiddenException>(action);

    /// <summary>Adds one row per organization (A, B, none) and returns their ids in that order.</summary>
    private async Task<string[]> SeedAsync<T>(AdminWorld world, Func<Guid?, string, T> create) where T : class
    {
        await using var db = _pg.CreateContext();
        var ids = new List<string>();
        foreach (var organization in new Guid?[] { world.A, world.B, null })
        {
            ids.Add("r" + Guid.NewGuid().ToString("N")[..12]);
            db.Add(create(organization, ids[^1]));
        }
        await db.SaveChangesAsync(Ct);
        return [.. ids];
    }

    private static EmailLog Email(Guid? organization, string id, string? template = null) => new()
    {
        Id = Guid.NewGuid(), PublicId = id, OrganizationId = organization, Subject = id, Content = "secret " + id, TemplateName = template,
        ToAddress = "to@example.test", FromAddress = "from@example.test", Status = EmailLogStatus.Failed,
        ScheduledDate = DateTime.UtcNow, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
    };

    // ---------- Email ----------

    [Fact]
    public async Task Email_logs()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var ids = await SeedAsync(world, (o, id) => Email(o, id));

        await world.AsAsync(world.AdminA, async sp =>
        {
            var service = sp.GetRequiredService<IEmailLogService>();
            Assert.Equal([ids[0]], (await service.GetAllAsync(100, 0)).Result!.Items.Select(e => e.Id));
            Assert.Equal("secret " + ids[0], (await service.GetAsync(ids[0])).Result!.Content);
            foreach (var id in ids[1..])
            {
                await NotFound(() => service.GetAsync(id));
                await NotFound(() => service.DeleteAsync(id));
                await NotFound(() => service.ResendAsync(id));
            }
            await service.DeleteMultipleAsync([.. ids[1..]]);
            Assert.Equal(1, (await service.ResendAllFailedAsync()).Result);
        });

        await world.AsAsync(world.Owner, async sp =>
        {
            var service = sp.GetRequiredService<IEmailLogService>();
            Assert.Superset(ids.ToHashSet(), (await service.GetAllAsync(1000, 0)).Result!.Items.Select(e => e.Id).ToHashSet());
            await service.ResendAsync(ids[1]);
            await service.DeleteAsync(ids[1]);
            await service.DeleteAsync(ids[2]);
        });

        // Resent in the organization of the email, not in that of whoever pressed the button.
        Assert.Equal([world.A, world.B], world.Submitted.Select(s => s.OrganizationId!.Value));
    }

    [Fact]
    public async Task The_link_in_an_invitation_or_reset_email_is_for_system_administrators()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var ids = await SeedAsync(world, (o, id) => Email(o, id, EmailTemplateName.PasswordResetLink));

        await world.AsAsync(world.AdminA, async sp =>
        {
            var service = sp.GetRequiredService<IEmailLogService>();
            Assert.DoesNotContain("secret", (await service.GetAsync(ids[0])).Result!.Content);
            Assert.DoesNotContain("secret", (await service.GetAllAsync(100, 0)).Result!.Items.Single().Content);
        });
        await world.AsAsync(world.Owner, async sp =>
            Assert.Contains("secret", (await sp.GetRequiredService<IEmailLogService>().GetAsync(ids[0])).Result!.Content));
        await using var db = _pg.CreateContext();
        Assert.DoesNotContain(await db.AuditLogs.Where(a => a.TableName == "EmailLogs").Select(a => a.NewValues).ToListAsync(Ct),
            values => values?.Contains("secret") == true); // null for the rows that another test deleted
    }

    [Fact]
    public async Task Queued_mail_is_logged_in_its_organization_and_mail_without_one_stays_with_the_owner()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var rootAdmin = await world.AddUserAsync("root", ApplicationRoles.Admin, (_pg.RootOrganizationId, OrganizationAccessScope.Self));
        await using var services = world.CreateServices();
        var worker = new BackgroundWorker(services.GetRequiredService<IServiceScopeFactory>(), Mock.Of<IBackgroundTaskWorker>(), new IScopeManagerMock());
        foreach (var organization in new Guid?[] { world.A, null })
        {
            await worker.SubmitAsync(new BackgroundRequestItem
            {
                RequestType = BackgroundRequestType.SendEmail, OrganizationId = organization,
                Content = new EmailRequest
                {
                    From = new EmailAddress { Address = "f@example.test", Name = "F" }, To = [new EmailAddress { Address = "t@example.test", Name = "T" }],
                    Subject = $"queued-{world.IdA}", Content = "secret-link", TemplateName = EmailTemplateName.PasswordResetLink
                }
            });
        }

        await using (var db = _pg.CreateContext())
        {
            Assert.Equivalent(new Guid?[] { world.A, null },
                await db.EmailLogs.Where(e => e.Subject == $"queued-{world.IdA}").Select(e => e.OrganizationId).ToListAsync(Ct), strict: true);
        }
        // The task itself is in the root organization, with the whole message as its payload.
        await world.AsAsync(rootAdmin, async sp =>
        {
            Assert.Empty((await sp.GetRequiredService<IEmailLogService>().GetAllAsync(100, 0)).Result!.Items);
            var jobs = (await sp.GetRequiredService<IJobDashboardService>().GetAllAsync(1000, 0, taskType: "SendEmail")).Result!.Items;
            Assert.NotEmpty(jobs);
            Assert.All(jobs, j => Assert.Equal("", j.Payload));
            var audit = (await sp.GetRequiredService<IAuditLogService>().GetAllAsync(1000, 0, tableName: "BackgroundTasks")).Result!.Items;
            Assert.NotEmpty(audit);
            Assert.All(audit, a => Assert.DoesNotContain("secret-link", a.NewValues));
        });
        await world.AsAsync(world.Owner, async sp => Assert.Contains(
            (await sp.GetRequiredService<IJobDashboardService>().GetAllAsync(1000, 0)).Result!.Items, j => j.Payload.Contains("secret-link")));
    }

    // ---------- Webhooks, API keys, feature flags ----------

    [Fact]
    public async Task Webhooks_and_their_deliveries()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var ids = await SeedAsync(world, (o, id) => new WebhookSubscription
        {
            Id = Guid.NewGuid(), PublicId = id, OrganizationId = o, EventType = "Test." + world.IdA, Url = "https://example.test", Secret = "s",
            IsActive = true, CreatedById = world.Owner.Id, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
        });
        // An event of B reaches B's subscription and the installation's, never A's.
        await world.AsAsync(world.AdminB, sp => sp.GetRequiredService<IWebhookDispatcher>().DispatchAsync("Test." + world.IdA, new { X = 1 }));
        Assert.Equivalent(ids[1..], world.Submitted.Select(s => ((WebhookDeliveryRequest)s.Content).SubscriptionPublicId), strict: true);

        await world.AsAsync(world.AdminA, async sp =>
        {
            var service = sp.GetRequiredService<IWebhookAdminService>();
            Assert.Equal([ids[0]], (await service.GetSubscriptionsAsync(100, 0)).Result!.Items.Select(w => w.Id));
            Assert.Empty((await service.GetDeliveriesAsync(100, 0)).Result!.Items);
            var mine = (await service.GetSubscriptionAsync(ids[0])).Result!;
            foreach (var id in ids[1..])
            {
                await NotFound(() => service.GetSubscriptionAsync(id));
                await NotFound(() => service.UpdateSubscriptionAsync(id, mine));
                await NotFound(() => service.DeleteSubscriptionAsync(id));
                await NotFound(() => service.GetDeliveriesAsync(100, 0, id));
            }
            mine.OrganizationId = world.IdB;
            await NotFound(() => service.UpdateSubscriptionAsync(ids[0], mine));
            await NotFound(() => service.CreateSubscriptionAsync(mine));
            // Without an organization it stays in, or goes to, the administrator's own.
            mine.OrganizationId = null;
            Assert.Equal(world.IdA, (await service.UpdateSubscriptionAsync(ids[0], mine)).Result!.OrganizationId);
            Assert.Equal(world.IdA, (await service.CreateSubscriptionAsync(mine)).Result!.OrganizationId);
        });

        await world.AsAsync(world.Owner, async sp =>
        {
            var service = sp.GetRequiredService<IWebhookAdminService>();
            Assert.Superset(ids.ToHashSet(), (await service.GetSubscriptionsAsync(1000, 0)).Result!.Items.Select(w => w.Id).ToHashSet());
            Assert.Single((await service.GetDeliveriesAsync(100, 0, ids[1])).Result!.Items);
            var system = (await service.GetSubscriptionAsync(ids[2])).Result!;
            Assert.Null((await service.UpdateSubscriptionAsync(ids[2], system)).Result!.OrganizationId);
            await service.DeleteSubscriptionAsync(ids[1]);
        });
    }

    [Fact]
    public async Task Api_keys()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var ids = await SeedAsync(world, (o, id) => new ApiKey
        {
            Id = Guid.NewGuid(), PublicId = id, OrganizationId = o, Name = id, KeyHash = id, Prefix = "dca_test", Scopes = [],
            CreatedById = world.Owner.Id, UpdatedById = world.Owner.Id, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
        });
        await world.AsAsync(world.Owner, sp => sp.GetRequiredService<Server.Services.Core.UserAdmin.IUserProfileService>().SetUserPermissionOverridesAsync(
            world.AdminA.PublicId, [new() { PermissionKey = PermissionDefinitions.Admin.Roles.Edit, IsGranted = false }]));

        await world.AsAsync(world.AdminA, async sp =>
        {
            var service = sp.GetRequiredService<IApiKeyAdminService>();
            Assert.Equal([ids[0]], (await service.GetKeysAsync(100, 0)).Result!.Items.Select(k => k.Id));
            foreach (var id in ids[1..])
                await NotFound(() => service.RevokeKeyAsync(id));
            await NotFound(() => service.CreateKeyAsync(new ApiKeyItem { Name = "x", OrganizationId = world.IdB }));
            await Forbidden(() => service.CreateKeyAsync(new ApiKeyItem { Name = "x", Scopes = [PermissionDefinitions.Admin.Roles.Edit] }));
            var created = (await service.CreateKeyAsync(new ApiKeyItem { Name = "x" })).Result!.Key;
            Assert.Equal(world.IdA, created.OrganizationId);
            Assert.DoesNotContain(PermissionDefinitions.Admin.Roles.Edit, created.Scopes!);
            await service.RevokeKeyAsync(ids[0]);
        });
        await world.AsAsync(world.Owner, async sp =>
        {
            var service = sp.GetRequiredService<IApiKeyAdminService>();
            Assert.Null((await service.CreateKeyAsync(new ApiKeyItem { Name = "x" })).Result!.Key.OrganizationId);
            await service.RevokeKeyAsync(ids[1]);
            await service.RevokeKeyAsync(ids[2]);
        });
    }

    [Fact]
    public async Task Feature_flags()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var ids = await SeedAsync(world, (o, id) => new FeatureFlag
        {
            Id = Guid.NewGuid(), PublicId = id, OrganizationId = o, Name = id, IsActive = true, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
        });

        await world.AsAsync(world.AdminA, async sp =>
        {
            var service = sp.GetRequiredService<IFeatureFlagAdminService>();
            Assert.Equal([ids[0]], (await service.GetFlagsAsync(100, 0)).Result!.Items.Select(f => f.Id));
            foreach (var id in ids[1..])
            {
                await NotFound(() => service.GetFlagAsync(id));
                await NotFound(() => service.UpdateFlagAsync(id, new FeatureFlagItem { Name = "x" }));
                await NotFound(() => service.DeleteFlagAsync(id));
            }
            await NotFound(() => service.CreateFlagAsync(new FeatureFlagItem { Name = "x", OrganizationId = world.IdB }));
            Assert.Equal(world.IdA, (await service.CreateFlagAsync(new FeatureFlagItem { Name = "x" + ids[0] })).Result!.OrganizationId);
        });
        await world.AsAsync(world.Owner, async sp =>
        {
            foreach (var id in ids)
                await sp.GetRequiredService<IFeatureFlagAdminService>().DeleteFlagAsync(id);
        });
    }

    // ---------- Settings, roles, audit ----------

    [Fact]
    public async Task Settings()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var rows = new List<Setting>();
        await using (var db = _pg.CreateContext())
        {
            foreach (var organization in new Guid?[] { world.A, world.B, null })
                rows.Add(new Setting { Id = Guid.NewGuid(), Category = world.IdA, Key = "K", Value = "\"v\"", OrganizationId = organization });
            rows.Add(new Setting { Id = Guid.NewGuid(), Category = world.IdA, Key = "K", Value = "\"v\"", UserId = world.AdminB.ApplicationUserId });
            db.AddRange(rows);
            await db.SaveChangesAsync(Ct);
        }
        var ids = rows.Select(r => r.Id.ToString()).ToList();

        await world.AsAsync(world.AdminA, async sp =>
        {
            var service = sp.GetRequiredService<ISettingsAdminService>();
            Assert.Equal([ids[0]], (await service.GetAllByScopeAsync("Organization")).Result!.Select(s => s.Id));
            await NotFound(() => service.GetAllByScopeAsync("Organization", world.B.ToString()));
            await Forbidden(() => service.GetAllByScopeAsync("System"));
            foreach (var id in ids.Skip(1))
            {
                await NotFound(() => service.UpdateSettingAsync(id, "\"changed\""));
                await NotFound(() => service.DeleteSettingAsync(id));
            }
            await Forbidden(() => service.CreateSettingAsync(new SettingItem { Category = "c", Key = "k", Value = "\"v\"", Scope = "System" }));
            await Forbidden(() => service.CreateSettingAsync(new SettingItem { Category = "c", Key = "k", Value = "\"v\"", Scope = "Nonsense" }));
            await NotFound(() => service.CreateSettingAsync(new SettingItem { Category = "c", Key = "k", Value = "\"v\"", Scope = "Organization", OrganizationId = world.B.ToString() }));
            Assert.Equal(world.A.ToString(), (await service.CreateSettingAsync(
                new SettingItem { Category = world.IdA, Key = "k2", Value = "\"v\"", Scope = "Organization" })).Result!.OrganizationId);
            await service.UpdateSettingAsync(ids[0], "\"changed\"");
        });
        await world.AsAsync(world.Owner, async sp =>
        {
            var service = sp.GetRequiredService<ISettingsAdminService>();
            Assert.Contains(ids[2], (await service.GetAllByScopeAsync("System")).Result!.Select(s => s.Id));
            Assert.Equal([ids[1]], (await service.GetAllByScopeAsync("Organization", world.B.ToString())).Result!.Select(s => s.Id));
            foreach (var id in ids)
                await service.DeleteSettingAsync(id);
        });
    }

    [Fact]
    public async Task Role_definitions()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var name = "R" + world.IdA;
        var role = await world.AsAsync(world.Owner, async sp =>
        {
            var service = sp.GetRequiredService<IRoleManagementService>();
            var id = (await service.CreateRoleAsync(new RoleItem { Name = name })).Result!.Id;
            await service.SetRolePermissionsAsync(id, new RolePermissionsRequest { PermissionKeys = [PermissionDefinitions.Admin.Roles.Edit] });
            Assert.Equal([PermissionDefinitions.Admin.Roles.Edit], (await service.GetRolePermissionKeysAsync(id)).Result!);
            return id;
        });

        await world.AsAsync(world.AdminA, async sp =>
        {
            var service = sp.GetRequiredService<IRoleManagementService>();
            await Forbidden(() => service.GetRolesAsync(10, 0, null, null));
            await Forbidden(() => service.GetRoleAsync(role));
            await Forbidden(() => service.GetRolePermissionKeysAsync(role));
            await Forbidden(() => service.CreateRoleAsync(new RoleItem { Name = "mine" }));
            await Forbidden(() => service.UpdateRoleAsync(role, new RoleItem { Name = "mine" }));
            await Forbidden(() => service.SetRolePermissionsAsync(role, new RolePermissionsRequest()));
            await Forbidden(() => service.DeleteRoleAsync(role));
            Assert.NotEmpty((await service.GetAllPermissionsAsync()).Result!); // the user page lists them
        });

        // A system administrator who lacks a permission cannot add it to a role, but can keep it there.
        var limited = await world.AddUserAsync("limited", ApplicationRoles.Admin, (_pg.RootOrganizationId, OrganizationAccessScope.WithChildren));
        await world.AsAsync(world.Owner, sp => sp.GetRequiredService<Server.Services.Core.UserAdmin.IUserProfileService>().SetUserPermissionOverridesAsync(
            limited.PublicId, [new() { PermissionKey = PermissionDefinitions.Admin.Users.Delete, IsGranted = false }]));
        await world.AsAsync(limited, async sp =>
        {
            var service = sp.GetRequiredService<IRoleManagementService>();
            await Forbidden(() => service.SetRolePermissionsAsync(role, new RolePermissionsRequest { PermissionKeys = [PermissionDefinitions.Admin.Users.Delete] }));
            await service.SetRolePermissionsAsync(role, new RolePermissionsRequest { PermissionKeys = [PermissionDefinitions.Admin.Users.View] });
        });
        await world.AsAsync(world.Owner, sp => sp.GetRequiredService<IRoleManagementService>().DeleteRoleAsync(role));
    }

    [Fact]
    public async Task Audit_logs()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        // Through the interceptor, which takes the organization from the changed row.
        await SeedAsync(world, (o, id) => new FeatureFlag
        {
            Id = Guid.NewGuid(), PublicId = id, OrganizationId = o, Name = "Audit" + id, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
        });

        static async Task<List<string>> RowsAsync(IServiceProvider sp) =>
            (await sp.GetRequiredService<IAuditLogService>().GetAllAsync(1000, 0)).Result!.Items.Select(a => a.TableName + a.NewValues).ToList();
        await world.AsAsync(world.AdminA, async sp =>
        {
            var row = Assert.Single(await RowsAsync(sp));
            Assert.StartsWith("FeatureFlags", row);
            Assert.Contains(world.A.ToString(), row);
        });
        await world.AsAsync(world.Owner, async sp =>
        {
            var rows = await RowsAsync(sp);
            Assert.Contains(rows, r => r.StartsWith("FeatureFlags") && r.Contains(world.B.ToString()));
            Assert.Contains(rows, r => r.StartsWith("AspNetUsers")); // written by the trigger, without an organization
        });
    }
}
