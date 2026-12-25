using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;

namespace DevInstance.DevCoreApp.Server.Services.Core.Authentication;

/// <summary>
/// Which organizations the current administrator may work with. Permissions say what a user may do; this
/// says where. Every administration service uses it, because users, organizations, settings, webhooks, API
/// keys, email and audit logs have no global organization filter.
/// </summary>
public interface IAdminScope
{
    /// <summary>
    /// True for a user assigned to the root organization with its children (the Owner, by default).
    /// Role definitions, system settings and rows without an organization are for these users only.
    /// The user still needs the permission for the action.
    /// </summary>
    Task<bool> IsSystemAdministratorAsync();

    /// <summary>Throws <c>ForbiddenException</c> with the message unless the user is a system administrator.</summary>
    Task EnsureSystemAdministratorAsync(string message);

    /// <summary>The rows the user may see: everything for a system administrator, else their visible organizations.</summary>
    Task<OrganizationFilter> GetFilterAsync();

    /// <summary>
    /// Whether the user has the organization together with its children, including children added later.
    /// Needed to give someone access with children, and to add or move organizations below it.
    /// </summary>
    Task<bool> HasWithChildrenAsync(Organization organization);

    /// <summary>
    /// The organization to store on a row whose organization is optional. A named one must be visible
    /// (404 otherwise). With no name, a system administrator gets null (the row belongs to the
    /// installation); anyone else gets <paramref name="current"/>, or their primary organization.
    /// </summary>
    Task<Guid?> ResolveOrganizationIdAsync(string? organizationPublicId, Guid? current = null);
}
