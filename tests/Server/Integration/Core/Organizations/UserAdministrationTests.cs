using System.Text;
using System.Text.Json;
using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks.Handlers;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Server.Services.Core.ImportExport;
using DevInstance.DevCoreApp.Server.Services.Core.UserAdmin;
using DevInstance.DevCoreApp.Shared.Model.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.ImportExport;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static DevInstance.DevCoreApp.Shared.Model.Core.Common.OrganizationAccessScope;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Organizations;

/// <summary>Which users an administrator of one organization can reach, and what access they can hand out.</summary>
public class UserAdministrationTests : IClassFixture<PostgresDatabase>
{
    private const string Password = "Secret-1-secret";

    private readonly PostgresDatabase _pg;

    public UserAdministrationTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IUserProfileService Users(IServiceProvider sp) => sp.GetRequiredService<IUserProfileService>();

    private static UserOrganizationItem In(Guid organization, OrganizationAccessScope scope = Self, bool primary = false) =>
        new() { OrganizationId = TwoOrganizations.PublicId(organization), Scope = scope, IsPrimary = primary };

    private static UserOrganizationItem InRoot(AdminWorld world, OrganizationAccessScope scope) =>
        new() { OrganizationId = world.IdRoot, Scope = scope, IsPrimary = true };

    private static UserProfileItem NewUser() => new() { Email = $"new-{Guid.NewGuid():N}@example.test", FirstName = "N", LastName = "U", MiddleName = "", PhoneNumber = "" };

    private static Task NotFound(Func<Task> action) => Assert.ThrowsAsync<RecordNotFoundException>(action);
    private static Task Forbidden(Func<Task> action) => Assert.ThrowsAsync<ForbiddenException>(action);

    private async Task<List<(Guid Organization, OrganizationAccessScope Scope, bool Primary)>> AssignmentsAsync(UserProfile user)
    {
        await using var db = _pg.CreateContext();
        return (await db.UserOrganizations.Where(o => o.UserId == user.ApplicationUserId).ToListAsync(Ct))
            .Select(o => (o.OrganizationId, o.Scope, o.IsPrimary)).ToList();
    }

    private async Task<(string Roles, int Overrides, string? Password)> AccountAsync(UserProfile user)
    {
        await using var db = _pg.CreateContext();
        var roles = await db.UserRoles.Where(r => r.UserId == user.ApplicationUserId)
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name!).ToListAsync(Ct);
        return (string.Join(",", roles),
            await db.UserPermissionOverrides.CountAsync(o => o.UserId == user.ApplicationUserId, Ct),
            await db.Users.Where(u => u.Id == user.ApplicationUserId).Select(u => u.PasswordHash).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_user_of_another_organization_is_not_found_by_list_or_id()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var id = world.AdminB.PublicId;
        await using (var db = _pg.CreateContext())
        {
            await db.UserProfiles.Where(p => p.Id == world.AdminB.Id).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.ProfilePicture, new byte[] { 1 }).SetProperty(p => p.ProfilePictureThumbnail, new byte[] { 1 })
                .SetProperty(p => p.ProfilePictureContentType, "image/jpeg"), Ct);
        }

        await world.AsAsync(world.AdminA, async sp =>
        {
            var users = Users(sp);
            var list = (await users.GetListAsync(100, 0, null!, null!)).Result!;
            Assert.Equal([world.AdminA.PublicId], list.Items.Select(u => u.Id));
            Assert.Equal(1, list.TotalCount);
            Assert.Empty((await users.GetListAsync(100, 0, null!, world.AdminB.Email)).Result!.Items);

            await NotFound(() => users.GetAsync(id));
            await NotFound(() => users.GetUserAccessStateAsync(id));
            await NotFound(() => users.GetUserOrganizationsAsync(id));
            await NotFound(() => users.GetUserPermissionOverridesAsync(id));
            await NotFound(() => users.GetEffectivePermissionsAsync(id));
            await NotFound(() => users.GetProfilePictureAsync(id));
            await NotFound(() => users.GetProfilePictureThumbnailAsync(id));

            await NotFound(() => users.UpdateUserAsync(id, world.AdminB.ToView(), ApplicationRoles.Client));
            await NotFound(() => users.DeleteUserAsync(id));
            await NotFound(() => users.SetUserPasswordAsync(id, Password));
            await NotFound(() => users.ResendInvitationAsync(id));
            await NotFound(() => users.SetUserOrganizationsAsync(id, [In(world.A, primary: true)]));
            await NotFound(() => users.SetUserPermissionOverridesAsync(id, []));
            await NotFound(() => users.DeleteProfilePictureAsync(id));
        });

        Assert.Equal((ApplicationRoles.Admin, 0, null), await AccountAsync(world.AdminB));
        Assert.Equal([(world.B, Self, true)], await AssignmentsAsync(world.AdminB));
    }

    [Fact]
    public async Task An_administrator_cannot_join_another_organization_or_place_users_there()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var member = await world.AddUserAsync("member", ApplicationRoles.Employee, (world.A, Self));

        await world.AsAsync(world.AdminA, async sp =>
        {
            var users = Users(sp);
            await NotFound(() => users.SetUserOrganizationsAsync(world.AdminA.PublicId, [In(world.A, primary: true), In(world.B)]));
            await NotFound(() => users.SetUserOrganizationsAsync(world.AdminA.PublicId, [InRoot(world, WithChildren)]));
            await NotFound(() => users.SetUserOrganizationsAsync(member.PublicId, [In(world.B, primary: true)]));
            await NotFound(() => users.CreateUserAsync(NewUser(), ApplicationRoles.Employee, world.IdB));
            // Not needed today, but it would include every organization added below A later.
            await Forbidden(() => users.SetUserOrganizationsAsync(world.AdminA.PublicId, [In(world.A, WithChildren, true)]));
        });

        Assert.Equal([(world.A, Self, true)], await AssignmentsAsync(world.AdminA));
        Assert.Equal([(world.A, Self, true)], await AssignmentsAsync(member));
    }

    [Fact]
    public async Task An_administrator_creates_users_in_their_own_organization_and_its_mail_stays_there()
    {
        var world = await AdminWorld.CreateAsync(_pg);

        var id = await world.AsAsync(world.AdminA, async sp =>
            (await Users(sp).CreateUserAsync(NewUser(), "employee", world.IdA)).Result!.Id);

        await world.AsAsync(world.AdminA, async sp =>
        {
            Assert.Equal(ApplicationRoles.Employee, (await Users(sp).GetAsync(id)).Result!.Roles);
            Assert.Equal(AdminWorld.Link, (await Users(sp).GetUserAccessStateAsync(id)).Result!.InvitationLink);
            await Users(sp).SetUserPasswordAsync(id, Password);
            await Users(sp).DeleteUserAsync(id);
        });
        await world.AsAsync(world.Owner, sp => Users(sp).CreateUserAsync(NewUser(), ApplicationRoles.Employee, world.IdB));

        Assert.Equal([world.A, world.B], world.Submitted.Select(s => s.OrganizationId!.Value));
    }

    [Fact]
    public async Task An_administrator_cannot_raise_their_own_access()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        // An Admin without one permission, so that there is something to gain.
        await world.AsAsync(world.Owner, sp => Users(sp).SetUserPermissionOverridesAsync(world.AdminA.PublicId,
            [new() { PermissionKey = PermissionDefinitions.Admin.Roles.Edit, IsGranted = false }]));

        await world.AsAsync(world.AdminA, async sp =>
        {
            var users = Users(sp);
            var self = world.AdminA.PublicId;
            // Any spelling: Identity finds a role whatever its case.
            foreach (var role in new[] { "Owner", "owner", "OWNER" })
                await Forbidden(() => users.UpdateUserAsync(self, world.AdminA.ToView(), role));
            await Forbidden(() => users.SetUserPermissionOverridesAsync(self, []));
            await Forbidden(() => users.SetUserPermissionOverridesAsync(self,
                [new() { PermissionKey = PermissionDefinitions.Admin.Roles.Edit, IsGranted = true }]));
            await Forbidden(() => users.CreateUserAsync(NewUser(), "owner", null));
            await Forbidden(() => users.CreateUserAsync(NewUser(), ApplicationRoles.Admin, null));
            await Assert.ThrowsAsync<BadRequestException>(() => users.CreateUserAsync(NewUser(), "Nonsense", null));
            Assert.DoesNotContain(ApplicationRoles.Admin, (await users.GetAvailableRolesAsync()).Result!);
        });

        Assert.Equal((ApplicationRoles.Admin, 1, null), await AccountAsync(world.AdminA));
        Assert.Empty(world.Submitted);
    }

    [Fact]
    public async Task A_user_with_more_access_in_the_same_organization_cannot_be_changed()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var owner = await world.AddUserAsync("ownerofa", ApplicationRoles.Owner, (world.A, Self));
        // A user manager: sees and edits users, nothing else.
        var manager = await world.AddUserAsync("manager", ApplicationRoles.Manager, (world.A, Self));
        await world.AsAsync(world.Owner, sp => Users(sp).SetUserPermissionOverridesAsync(manager.PublicId, new[]
        {
            PermissionDefinitions.Admin.Users.View, PermissionDefinitions.Admin.Users.Edit, PermissionDefinitions.Admin.Users.Delete
        }.Select(k => new PermissionOverrideItem { PermissionKey = k, IsGranted = true }).ToList()));
        var viewer = await world.AddUserAsync("viewer", "User", (world.A, Self));

        foreach (var (actor, target) in new[] { (world.AdminA, owner), (manager, world.AdminA), (manager, owner) })
        {
            await world.AsAsync(actor, async sp =>
            {
                var users = Users(sp);
                Assert.Equal(target.PublicId, (await users.GetAsync(target.PublicId)).Result!.Id);
                Assert.Null((await users.GetUserAccessStateAsync(target.PublicId)).Result!.InvitationLink);
                var item = target.ToView();
                item.FirstName = "Changed";
                await Forbidden(() => users.UpdateUserAsync(target.PublicId, item, target == owner ? "Owner" : "Admin"));
                await Forbidden(() => users.UpdateUserAsync(target.PublicId, item, ApplicationRoles.Client));
                await Forbidden(() => users.SetUserPasswordAsync(target.PublicId, Password));
                await Forbidden(() => users.ResendInvitationAsync(target.PublicId));
                await Forbidden(() => users.DeleteUserAsync(target.PublicId));
                await Forbidden(() => users.SetUserPermissionOverridesAsync(target.PublicId, []));
                await Forbidden(() => users.SetUserOrganizationsAsync(target.PublicId, [In(world.A, primary: true)]));
                await Forbidden(() => users.DeleteProfilePictureAsync(target.PublicId));
            });
        }

        // Viewing a user is not enough for the link that opens the account.
        var colleague = await world.AddUserAsync("colleague", ApplicationRoles.Employee, (world.A, Self));
        await world.AsAsync(viewer, async sp =>
            Assert.Null((await Users(sp).GetUserAccessStateAsync(colleague.PublicId)).Result!.InvitationLink));
    }

    [Fact]
    public async Task Editing_a_user_of_both_organizations_keeps_what_the_administrator_cannot_see()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var a2 = await world.AddChildAsync(world.A);
        var adminBoth = await world.AddUserAsync("both", ApplicationRoles.Admin, (world.A, WithChildren));
        var shared = await world.AddUserAsync("shared", ApplicationRoles.Employee, (world.B, Self), (world.A, Self));

        await world.AsAsync(adminBoth, async sp =>
        {
            var users = Users(sp);
            // The list and the assignments show nothing of B.
            Assert.Equal("", (await users.GetListAsync(100, 0, null!, shared.Email)).Result!.Items.Single().OrganizationName);
            Assert.Equal([world.IdA], (await users.GetUserOrganizationsAsync(shared.PublicId)).Result!.Select(o => o.OrganizationId));

            await Assert.ThrowsAsync<BusinessRuleException>(() => users.SetUserOrganizationsAsync(shared.PublicId, [In(world.A, primary: true)]));
            await users.SetUserOrganizationsAsync(shared.PublicId, [In(a2)]);

            var item = shared.ToView();
            item.FirstName = "Renamed";
            Assert.Equal("Renamed", (await users.UpdateUserAsync(shared.PublicId, item, ApplicationRoles.Employee)).Result!.FirstName);

            // These reach into B, so they need an administrator of both.
            await Forbidden(() => users.UpdateUserAsync(shared.PublicId, item, ApplicationRoles.Admin));
            item.Email = "taken-over@example.test";
            await Forbidden(() => users.UpdateUserAsync(shared.PublicId, item, ApplicationRoles.Employee));
            await Forbidden(() => users.SetUserPasswordAsync(shared.PublicId, Password));
            await Forbidden(() => users.DeleteUserAsync(shared.PublicId));
            await Forbidden(() => users.SetUserPermissionOverridesAsync(shared.PublicId, []));
            Assert.Null((await users.GetUserAccessStateAsync(shared.PublicId)).Result!.InvitationLink);
        });

        Assert.Equivalent(new[] { (world.B, Self, true), (a2, Self, false) }, await AssignmentsAsync(shared), strict: true);
        Assert.Equal((ApplicationRoles.Employee, 0, null), await AccountAsync(shared));

        // Taken out of A completely: gone for its administrator, still in B.
        await world.AsAsync(adminBoth, async sp =>
        {
            await Users(sp).SetUserOrganizationsAsync(shared.PublicId, []);
            await NotFound(() => Users(sp).GetAsync(shared.PublicId));
        });
        Assert.Equal([(world.B, Self, true)], await AssignmentsAsync(shared));
    }

    [Fact]
    public async Task Removing_the_visible_primary_organization_makes_a_hidden_one_primary()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var shared = await world.AddUserAsync("shared", ApplicationRoles.Employee, (world.A, Self), (world.B, Self));

        await world.AsAsync(world.AdminA, sp => Users(sp).SetUserOrganizationsAsync(shared.PublicId, []));

        Assert.Equal([(world.B, Self, true)], await AssignmentsAsync(shared));
        await using var db = _pg.CreateContext();
        Assert.Equal(world.B, await db.Users.Where(u => u.Id == shared.ApplicationUserId).Select(u => u.PrimaryOrganizationId).SingleAsync(Ct));
    }

    [Fact]
    public async Task An_administrator_of_the_root_alone_is_not_a_system_administrator()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var rootOnly = await world.AddUserAsync("rootonly", ApplicationRoles.Admin, (_pg.RootOrganizationId, Self));
        var system = await world.AddUserAsync("system", ApplicationRoles.Admin, (_pg.RootOrganizationId, WithChildren));

        await world.AsAsync(rootOnly, async sp =>
        {
            Assert.False((await sp.GetRequiredService<ICurrentUserService>().GetAsync()).Result!.IsSystemAdministrator);
            await NotFound(() => Users(sp).GetAsync(world.AdminA.PublicId));
            // Same permissions, but the account reaches every organization.
            await Forbidden(() => Users(sp).SetUserPasswordAsync(system.PublicId, Password));
            await Forbidden(() => Users(sp).SetUserOrganizationsAsync(rootOnly.PublicId, [InRoot(world, WithChildren)]));
            await Forbidden(() => Users(sp).SetUserOrganizationsAsync(system.PublicId, [InRoot(world, Self)]));
        });
        await world.AsAsync(system, async sp =>
        {
            Assert.True((await sp.GetRequiredService<ICurrentUserService>().GetAsync()).Result!.IsSystemAdministrator);
            await Users(sp).SetUserPasswordAsync(world.AdminA.PublicId, Password);
            await Forbidden(() => Users(sp).SetUserPasswordAsync(world.Owner.PublicId, Password));
        });
    }

    [Fact]
    public async Task The_owner_manages_the_users_of_every_organization()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var unassigned = await world.AddUserAsync("unassigned", ApplicationRoles.Employee);
        var other = await world.AddUserAsync("other", ApplicationRoles.Employee, (world.B, Self));

        await world.AsAsync(world.AdminA, sp => NotFound(() => Users(sp).GetAsync(unassigned.PublicId)));
        await world.AsAsync(world.Owner, async sp =>
        {
            var users = Users(sp);
            var ids = (await users.GetListAsync(1000, 0, null!, null!)).Result!.Items.Select(u => u.Id).ToList();
            Assert.All(new[] { world.AdminA, world.AdminB, unassigned, other }, u => Assert.Contains(u.PublicId, ids));

            await users.SetUserOrganizationsAsync(unassigned.PublicId, [In(world.B, WithChildren, true), In(world.A)]);
            await users.SetUserPasswordAsync(world.AdminB.PublicId, Password);
            await users.SetUserPermissionOverridesAsync(world.AdminB.PublicId, [new() { PermissionKey = PermissionDefinitions.Admin.Users.Edit, IsGranted = true }]);
            var item = world.AdminB.ToView();
            item.Email = $"renamed-{Guid.NewGuid():N}@example.test";
            Assert.Equal("Owner", (await users.UpdateUserAsync(world.AdminB.PublicId, item, ApplicationRoles.Owner)).Result!.Roles);
            Assert.Equal([ApplicationRoles.Admin, ApplicationRoles.Manager, ApplicationRoles.Employee, ApplicationRoles.Client], (await users.GetAvailableRolesAsync()).Result!);
            Assert.Equal(AdminWorld.Link, (await users.GetUserAccessStateAsync(other.PublicId)).Result!.InvitationLink);
            await users.DeleteUserAsync(other.PublicId);
            await NotFound(() => users.GetAsync(other.PublicId));
        });

        Assert.Equivalent(new[] { (world.B, WithChildren, true), (world.A, Self, false) }, await AssignmentsAsync(unassigned), strict: true);
        var (roles, overrides, password) = await AccountAsync(world.AdminB);
        Assert.Equal(("Owner", 1), (roles, overrides));
        Assert.NotNull(password);
    }

    [Fact]
    public async Task A_user_may_still_edit_their_own_profile_without_an_organization()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var nobody = await world.AddUserAsync("nobody", null);

        await world.AsAsync(nobody, async sp =>
        {
            var item = nobody.ToView();
            item.FirstName = "Me";
            Assert.Equal("Me", (await Users(sp).UpdateCurrentUserAsync(item)).Result!.FirstName);
            await Users(sp).DeleteProfilePictureAsync(nobody.PublicId);
            Assert.Empty((await Users(sp).GetListAsync(10, 0, null!, null!)).Result!.Items);
        });
    }

    [Fact]
    public async Task A_background_import_has_the_access_of_the_user_who_started_it()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        // Without this permission the administrator has less than the Admin role gives.
        await world.AsAsync(world.Owner, sp => Users(sp).SetUserPermissionOverridesAsync(world.AdminA.PublicId,
            [new() { PermissionKey = PermissionDefinitions.Admin.Roles.Edit, IsGranted = false }]));
        var good = $"good-{Guid.NewGuid():N}@example.test";
        var tooMuch = $"admin-{Guid.NewGuid():N}@example.test";
        var csv = $"Email,FirstName,LastName,Role\n{good},G,U,Employee\n{tooMuch},T,M,Admin\n{world.AdminB.Email},Taken,Over,Client\n";
        var columns = new[] { "Email", "FirstName", "LastName", "Role" }
            .Select((f, i) => new ImportColumnMappingItem { SourceColumnIndex = i, TargetField = f }).ToList();

        var session = await world.AsAsync(world.AdminA, async sp => (await sp.GetRequiredService<IImportExportService>()
            .ValidateAsync(new MemoryStream(Encoding.UTF8.GetBytes(csv)), "users.csv", "UserProfile", columns, world.IdA)).Result!.SessionId);

        // What the worker does: a scope with the task's organization and no user.
        await using (var services = world.CreateServices())
        await using (var scope = services.CreateAsyncScope())
        {
            TwoOrganizations.ActIn(scope.ServiceProvider, world.A);
            await new ImportDataTaskHandler(new IScopeManagerMock()).HandleAsync(
                JsonSerializer.Serialize(new ImportDataRequest { SessionId = session }), scope.ServiceProvider, Ct);
        }

        await using var db = _pg.CreateSystemContext();
        var stored = await db.ImportSessions.SingleAsync(s => s.PublicId == session, Ct);
        Assert.Equal((ImportSessionStatus.CompletedWithErrors, 1, 0), (stored.Status, stored.ImportedRows, stored.UpdatedRows));
        Assert.Contains("cannot assign the role", stored.ErrorMessage);
        Assert.Contains("not found", stored.ErrorMessage);
        var created = await db.UserProfiles.SingleAsync(p => p.Email == good, Ct);
        Assert.Equal([(world.A, Self, true)], await AssignmentsAsync(created));
        Assert.False(await db.UserProfiles.AnyAsync(p => p.Email == tooMuch, Ct));
        Assert.Equal(ApplicationRoles.Admin, (await AccountAsync(world.AdminB)).Roles);
    }
}
