using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.UserAdmin;

[BlazorService]
public class UserAccessGuard : IUserAccessGuard
{
    private readonly IQueryRepositoryFactory repositoryFactory;
    private readonly IAuthorizationContext authorizationContext;
    private readonly IPermissionService permissionService;
    private readonly IAdminScope adminScope;
    private readonly UserManager<ApplicationUser> userManager;
    private readonly RoleManager<ApplicationRole> roleManager;

    public UserAccessGuard(IQueryRepositoryFactory repositoryFactory,
                           IAuthorizationContext authorizationContext,
                           IPermissionService permissionService,
                           IAdminScope adminScope,
                           UserManager<ApplicationUser> userManager,
                           RoleManager<ApplicationRole> roleManager)
    {
        this.repositoryFactory = repositoryFactory;
        this.authorizationContext = authorizationContext;
        this.permissionService = permissionService;
        this.adminScope = adminScope;
        this.userManager = userManager;
        this.roleManager = roleManager;
    }

    public async Task EnsureCanManageAsync(ApplicationUser user)
    {
        if (!await HasNoMoreAccessAsync(user))
            throw new ForbiddenException("This user has more access than you do, so you cannot change the account.");
    }

    public async Task EnsureCanManageAccountAsync(ApplicationUser user)
    {
        await EnsureCanManageAsync(user);

        if (!await CoversOrganizationsAsync(user))
        {
            throw new ForbiddenException("This user also has access to organizations that you do not manage. "
                + "Only an administrator of all of them can do this.");
        }
    }

    public async Task<bool> CanManageAccountAsync(ApplicationUser user) =>
        await HasNoMoreAccessAsync(user) && await CoversOrganizationsAsync(user);

    public async Task<bool> CanGrantRoleAsync(string role)
    {
        var stored = await roleManager.FindByNameAsync(role);
        return stored?.Name != null && await CanGrantStoredRoleAsync(stored.Name);
    }

    public async Task<string> EnsureCanGrantRoleAsync(string role)
    {
        var name = (await roleManager.FindByNameAsync(role))?.Name
            ?? throw new BadRequestException($"There is no role '{role}'.");

        if (!await CanGrantStoredRoleAsync(name))
            throw new ForbiddenException($"You cannot assign the role '{name}': it gives more access than you have.");

        return name;
    }

    public async Task EnsureCanSetOverridesAsync(ApplicationUser user, IReadOnlyList<PermissionOverrideItem> overrides)
    {
        await using var repo = repositoryFactory.Create();
        var result = await GetRolePermissionsAsync(repo, await userManager.GetRolesAsync(user));

        // The result and not the change: removing a denial grants the permission too.
        result.ExceptWith(overrides.Where(o => !o.IsGranted).Select(o => o.PermissionKey));
        result.UnionWith(overrides.Where(o => o.IsGranted).Select(o => o.PermissionKey));

        var own = await permissionService.GetEffectivePermissionsAsync();
        var missing = result.Where(key => !own.Contains(key)).Order(StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
            throw new ForbiddenException($"You cannot give permissions that you do not have: {string.Join(", ", missing)}.");
    }

    private async Task<bool> HasNoMoreAccessAsync(ApplicationUser user)
    {
        var roles = await userManager.GetRolesAsync(user);
        if (!roles.All(HoldsPrivilegedRole))
            return false;

        await using var repo = repositoryFactory.Create();
        var permissions = await GetRolePermissionsAsync(repo, roles);
        var overrides = await repo.GetUserPermissionOverrideQuery(authorizationContext.CurrentProfile)
            .ByUserId(user.Id)
            .Select()
            .Select(o => new { o.Permission!.Key, o.IsGranted })
            .ToListAsync();
        permissions.ExceptWith(overrides.Where(o => !o.IsGranted).Select(o => o.Key));
        permissions.UnionWith(overrides.Where(o => o.IsGranted).Select(o => o.Key));

        return permissions.IsSubsetOf(await permissionService.GetEffectivePermissionsAsync());
    }

    private async Task<bool> CoversOrganizationsAsync(ApplicationUser user)
    {
        await using var repo = repositoryFactory.Create();
        var assignments = await repo.GetUserOrganizationQuery(authorizationContext.CurrentProfile)
            .ByUserId(user.Id)
            .IncludeOrganization()
            .Select()
            .ToListAsync();

        var filter = await adminScope.GetFilterAsync();
        foreach (var assignment in assignments)
        {
            if (!filter.Includes(assignment.OrganizationId))
                return false;

            if (assignment.Scope == OrganizationAccessScope.WithChildren
                && !await adminScope.HasWithChildrenAsync(assignment.Organization!))
                return false;
        }

        return true;
    }

    private async Task<bool> CanGrantStoredRoleAsync(string role)
    {
        if (!HoldsPrivilegedRole(role))
            return false;

        await using var repo = repositoryFactory.Create();
        var permissions = await GetRolePermissionsAsync(repo, [role]);
        return permissions.IsSubsetOf(await permissionService.GetEffectivePermissionsAsync());
    }

    /// <summary>
    /// Owner and Admin are more than their permissions: Admin has the same ones as Owner by default, and some
    /// endpoints ask for the role itself. An Owner may give both, an Admin only Admin.
    /// </summary>
    private bool HoldsPrivilegedRole(string role)
    {
        var user = authorizationContext.User;
        return role switch
        {
            ApplicationRoles.Owner => user?.IsInRole(ApplicationRoles.Owner) == true,
            ApplicationRoles.Admin => user?.IsInRole(ApplicationRoles.Owner) == true || user?.IsInRole(ApplicationRoles.Admin) == true,
            _ => true
        };
    }

    private static async Task<HashSet<string>> GetRolePermissionsAsync(IQueryRepository repo, IEnumerable<string> roles) =>
        new(await repo.GetRolePermissionQuery(null!).GetPermissionKeysForRoleNamesAsync(roles.ToList()), StringComparer.Ordinal);
}
