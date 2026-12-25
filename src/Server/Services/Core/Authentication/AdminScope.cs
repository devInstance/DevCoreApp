using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.Authentication;

[BlazorService]
public class AdminScope : IAdminScope
{
    private readonly IQueryRepositoryFactory repositoryFactory;
    private readonly IAuthorizationContext authorizationContext;
    private readonly IOperationContext operationContext;

    private Access? access;

    public AdminScope(IQueryRepositoryFactory repositoryFactory,
                      IAuthorizationContext authorizationContext,
                      IOperationContext operationContext)
    {
        this.repositoryFactory = repositoryFactory;
        this.authorizationContext = authorizationContext;
        this.operationContext = operationContext;
    }

    public async Task<bool> IsSystemAdministratorAsync() => (await GetAccessAsync()).IsSystemAdministrator;

    public async Task EnsureSystemAdministratorAsync(string message)
    {
        if (!await IsSystemAdministratorAsync())
            throw new ForbiddenException(message);
    }

    public async Task<OrganizationFilter> GetFilterAsync() =>
        await IsSystemAdministratorAsync()
            ? OrganizationFilter.Unrestricted
            : OrganizationFilter.Only(operationContext.VisibleOrganizationIds);

    public async Task<bool> HasWithChildrenAsync(Organization organization)
    {
        var current = await GetAccessAsync();
        if (current.IsSystemAdministrator)
            return true;

        // The visible set too: a token bound to one organization sees less than its user.
        return operationContext.VisibleOrganizationIds.Contains(organization.Id)
            && current.PathsWithChildren.Any(path =>
                organization.Path == path || organization.Path.StartsWith(path + "/", StringComparison.Ordinal));
    }

    public async Task<Guid?> ResolveOrganizationIdAsync(string? organizationPublicId, Guid? current = null)
    {
        if (string.IsNullOrWhiteSpace(organizationPublicId))
        {
            if (await IsSystemAdministratorAsync())
                return null;

            return current ?? operationContext.PrimaryOrganizationId
                ?? throw new BusinessRuleException("Your account is not assigned to an organization.");
        }

        await using var repo = repositoryFactory.Create();
        return await repo.GetOrganizationsQuery(authorizationContext.CurrentProfile)
            .ByPublicId(organizationPublicId)
            .OfOrganizations(await GetFilterAsync())
            .Select()
            .Select(o => (Guid?)o.Id)
            .FirstOrDefaultAsync()
            ?? throw new RecordNotFoundException("Organization not found.");
    }

    /// <summary>
    /// Read from the assignments and not from the visible set, which cannot tell "this organization" from
    /// "this organization with its children" while it has none. Once per request.
    /// </summary>
    private async Task<Access> GetAccessAsync()
    {
        if (access != null)
            return access;

        var profile = authorizationContext.CurrentProfile;
        if (profile == null)
            return access = new Access(false, []);

        await using var repo = repositoryFactory.Create();
        var withChildren = await repo.GetUserOrganizationQuery(profile)
            .ByUserId(profile.ApplicationUserId)
            .Select()
            .Where(uo => uo.Scope == OrganizationAccessScope.WithChildren)
            .Select(uo => new { uo.OrganizationId, uo.Organization!.Path })
            .ToListAsync();

        // The same root that setup and OwnerOrganizationSeeder give the Owner.
        var rootId = await repo.GetOrganizationsQuery(profile)
            .ByParentId(null)
            .Select()
            .OrderBy(o => o.SortOrder)
            .ThenBy(o => o.CreateDate)
            .Select(o => (Guid?)o.Id)
            .FirstOrDefaultAsync();

        var isSystemAdministrator = rootId is { } root
            && operationContext.VisibleOrganizationIds.Contains(root)
            && withChildren.Any(a => a.OrganizationId == root);

        return access = new Access(isSystemAdministrator, withChildren.Select(a => a.Path).ToList());
    }

    private sealed record Access(bool IsSystemAdministrator, IReadOnlyList<string> PathsWithChildren);
}
