using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;

namespace DevInstance.DevCoreApp.Server.Services.Core.UserAdmin;

/// <summary>
/// Stops an administrator from giving anyone, including themselves, more access than they have. Each
/// <c>Ensure</c> method throws <c>ForbiddenException</c>. Whether the user is visible at all is checked
/// before, with the organization filter.
/// </summary>
public interface IUserAccessGuard
{
    /// <summary>The user has no role or permission that the administrator lacks. Enough to edit names and assignments.</summary>
    Task EnsureCanManageAsync(ApplicationUser user);

    /// <summary>
    /// <see cref="EnsureCanManageAsync"/>, and the administrator covers every organization of the user. For
    /// whatever takes effect in all of them or takes the account over: delete, password, email, role,
    /// permission overrides, invitation link.
    /// </summary>
    Task EnsureCanManageAccountAsync(ApplicationUser user);

    /// <summary>The same check as <see cref="EnsureCanManageAccountAsync"/>, without throwing.</summary>
    Task<bool> CanManageAccountAsync(ApplicationUser user);

    /// <summary>Whether the administrator may give the role to someone. False for a role that does not exist.</summary>
    Task<bool> CanGrantRoleAsync(string role);

    /// <summary>Returns the role's stored name: Identity ignores case, permission lookups do not.</summary>
    Task<string> EnsureCanGrantRoleAsync(string role);

    /// <summary>The user's role together with these overrides gives nothing that the administrator lacks.</summary>
    Task EnsureCanSetOverridesAsync(ApplicationUser user, IReadOnlyList<PermissionOverrideItem> overrides);
}
