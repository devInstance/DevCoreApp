using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Model.Core.Organizations;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Common.Model;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.Organizations;

[BlazorService]
public class OrganizationService : BaseService, IOrganizationService
{
    private readonly IScopeLog log;
    private readonly IOperationContext _operationContext;
    private readonly IAdminScope _adminScope;
    private readonly IOrganizationContextResolver _organizationResolver;

    public OrganizationService(IScopeManager logManager,
                               ITimeProvider timeProvider,
                              IQueryRepositoryFactory repositoryFactory,
                               IAuthorizationContext authorizationContext,
                               IOperationContext operationContext,
                               IAdminScope adminScope,
                               IOrganizationContextResolver organizationResolver)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        _operationContext = operationContext;
        _adminScope = adminScope;
        _organizationResolver = organizationResolver;
    }

    public async Task<ServiceActionResult<PagedList<OrganizationItem>>> GetAllAsync(
        int? top, int? page, string? sortField = null, bool? isAsc = null,
        string? search = null, bool? isActive = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var filter = await _adminScope.GetFilterAsync();
        var query = repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile).OfOrganizations(filter);

        if (!string.IsNullOrEmpty(search))
            query = query.Search(search);

        if (isActive.HasValue)
            query = query.ByIsActive(isActive.Value);

        query = !string.IsNullOrEmpty(sortField)
            ? query.SortBy(sortField, isAsc ?? true)
            : query.SortBy("Path", true);

        var totalCount = await query.Clone().Select().CountAsync();
        var orgs = await query.Paginate(top, page).Select()
            .Include(o => o.Parent)
            .ToListAsync();

        var items = orgs.Select(o => ToView(o, filter)).ToArray();

        string[]? sortBy = !string.IsNullOrEmpty(sortField)
            ? new[] { (isAsc == false ? "-" : "") + sortField }
            : null;

        var modelList = PagedList.Create(items, totalCount, top, page, sortBy, search);
        return ServiceActionResult<PagedList<OrganizationItem>>.OK(modelList);
    }

    public async Task<ServiceActionResult<List<OrganizationItem>>> GetTreeAsync()
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var filter = await _adminScope.GetFilterAsync();
        var orgs = await repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile)
            .OfOrganizations(filter)
            .SortBy("Path", true)
            .Select()
            .Include(o => o.Parent)
            .ToListAsync();

        var items = orgs.Select(o => ToView(o, filter)).ToList();
        return ServiceActionResult<List<OrganizationItem>>.OK(items);
    }

    public async Task<ServiceActionResult<OrganizationItem>> GetAsync(string publicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var filter = await _adminScope.GetFilterAsync();
        var org = await repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile)
            .ByPublicId(publicId)
            .OfOrganizations(filter)
            .Select()
            .Include(o => o.Parent)
            .FirstOrDefaultAsync();

        if (org == null)
            throw new RecordNotFoundException("Organization not found.");

        return ServiceActionResult<OrganizationItem>.OK(ToView(org, filter));
    }

    public async Task<ServiceActionResult<OrganizationItem?>> GetCurrentAsync()
    {
        using var l = log.TraceScope();

        var orgId = _operationContext.PrimaryOrganizationId;
        if (!orgId.HasValue)
            return ServiceActionResult<OrganizationItem?>.OK(null);

        await using var repo = RepositoryFactory.Create();

        // Filtered by Id directly: IOrganizationsQuery exposes ByPublicId but no ById,
        // and PrimaryOrganizationId is the internal Guid.
        var org = await repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile)
            .Select()
            .Include(o => o.Parent)
            .FirstOrDefaultAsync(o => o.Id == orgId.Value);

        // Missing rather than throwing: callers use this as a default, and a user whose primary
        // org is not visible to them should degrade to "none", not fail the whole operation.
        return ServiceActionResult<OrganizationItem?>.OK(
            org == null ? null : ToView(org, await _adminScope.GetFilterAsync()));
    }

    /// <summary>An organization at the top of what the user sees has no parent as far as they know.</summary>
    private static OrganizationItem ToView(Organization org, OrganizationFilter filter)
    {
        var item = org.ToView();
        if (!filter.Includes(org.ParentId))
            item.ParentId = null;
        return item;
    }

    /// <summary>
    /// The code becomes a segment of <c>Path</c>, and access with children is decided by path prefix. A
    /// separator in it would place the organization below another one.
    /// </summary>
    private static void EnsureValidCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Contains('/'))
            throw new BadRequestException("The code is required and cannot contain '/'.", nameof(OrganizationItem.Code));
    }

    public async Task<ServiceActionResult<OrganizationItem>> CreateAsync(OrganizationItem item, string? parentPublicId)
    {
        using var l = log.TraceScope();

        EnsureValidCode(item.Code);
        if (string.IsNullOrEmpty(parentPublicId))
            await _adminScope.EnsureSystemAdministratorAsync("Only a system administrator can create an organization without a parent.");

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile);

        // Validate code uniqueness
        var existing = await query.Clone().ByCode(item.Code).Select().FirstOrDefaultAsync();
        if (existing != null)
            throw new RecordConflictException($"An organization with code '{item.Code}' already exists.");

        Organization? parent = null;
        if (!string.IsNullOrEmpty(parentPublicId))
        {
            parent = await query.Clone().ByPublicId(parentPublicId)
                .OfOrganizations(await _adminScope.GetFilterAsync()).Select().FirstOrDefaultAsync();
            if (parent == null)
                throw new RecordNotFoundException("Parent organization not found.");

            await EnsureWithChildrenAsync(parent);
        }

        var org = query.CreateNew();
        org.Name = item.Name;
        org.Code = item.Code;
        org.Type = item.Type;
        org.SortOrder = item.SortOrder;
        org.Settings = item.Settings;
        org.Location = item.Location;
        org.ContactPerson = item.ContactPerson;
        org.ContactPhone = item.ContactPhone.NormalizePhoneOrNull();
        org.ContactEmail = item.ContactEmail;
        org.IsActive = true;

        if (parent != null)
        {
            org.ParentId = parent.Id;
            org.Level = parent.Level + 1;
            org.Path = $"{parent.Path}/{item.Code}";
        }
        else
        {
            org.Level = 0;
            org.Path = $"/{item.Code}";
        }

        await query.AddAsync(org);
        _organizationResolver.InvalidateAll();

        l.I($"Organization created: {org.Name} ({org.Code}) at {org.Path}");
        return ServiceActionResult<OrganizationItem>.OK(org.ToView());
    }

    public async Task<ServiceActionResult<OrganizationItem>> UpdateAsync(string publicId, OrganizationItem item)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile);
        var filter = await _adminScope.GetFilterAsync();
        var org = await query.ByPublicId(publicId).OfOrganizations(filter).Select()
            .Include(o => o.Parent)
            .FirstOrDefaultAsync();

        if (org == null)
            throw new RecordNotFoundException("Organization not found.");

        // If code changed, check uniqueness and recompute paths
        var codeChanged = !string.Equals(org.Code, item.Code, StringComparison.Ordinal);
        // The first root by sort order decides who is a system administrator.
        if (org.ParentId == null && org.SortOrder != item.SortOrder)
            await _adminScope.EnsureSystemAdministratorAsync("Only a system administrator can reorder root organizations.");

        if (codeChanged)
        {
            EnsureValidCode(item.Code);
            var duplicate = await repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile)
                .ByCode(item.Code).Select().FirstOrDefaultAsync();
            if (duplicate != null && duplicate.Id != org.Id)
                throw new RecordConflictException($"An organization with code '{item.Code}' already exists.");
        }

        var oldPath = org.Path;
        org.Name = item.Name;
        org.Code = item.Code;
        org.Type = item.Type;
        org.SortOrder = item.SortOrder;
        org.Settings = item.Settings;
        org.Location = item.Location;
        org.ContactPerson = item.ContactPerson;
        org.ContactPhone = item.ContactPhone.NormalizePhoneOrNull();
        org.ContactEmail = item.ContactEmail;

        if (codeChanged)
        {
            var parentPath = org.Parent != null ? org.Parent.Path : string.Empty;
            org.Path = $"{parentPath}/{item.Code}";
            await query.UpdateAsync(org);
            await RecomputeSubtreePathsAsync(repo, oldPath, org.Path);
        }
        else
        {
            await query.UpdateAsync(org);
        }

        l.I($"Organization updated: {org.Name} ({org.Code})");
        return ServiceActionResult<OrganizationItem>.OK(ToView(org, filter));
    }

    public async Task<ServiceActionResult<OrganizationItem>> ToggleActiveAsync(string publicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile);
        var org = await query.ByPublicId(publicId).OfOrganizations(await _adminScope.GetFilterAsync())
            .Select().FirstOrDefaultAsync();

        if (org == null)
            throw new RecordNotFoundException("Organization not found.");

        if (org.Level == 0)
            throw new BusinessRuleException("Cannot deactivate the root organization.");

        org.IsActive = !org.IsActive;
        await query.UpdateAsync(org);

        l.I($"Organization {(org.IsActive ? "activated" : "deactivated")}: {org.Name}");
        return ServiceActionResult<OrganizationItem>.OK(org.ToView());
    }

    public async Task<ServiceActionResult<OrganizationItem>> MoveAsync(string publicId, string newParentPublicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile);
        var org = await query.ByPublicId(publicId).OfOrganizations(await _adminScope.GetFilterAsync())
            .Select().FirstOrDefaultAsync();

        if (org == null)
            throw new RecordNotFoundException("Organization not found.");

        if (org.Level == 0)
            throw new BusinessRuleException("Cannot move the root organization.");

        var newParent = await repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile)
            .ByPublicId(newParentPublicId).OfOrganizations(await _adminScope.GetFilterAsync()).Select().FirstOrDefaultAsync();

        if (newParent == null)
            throw new RecordNotFoundException("Target parent organization not found.");

        // Both: the children move along, and the new parent's administrators get access to them.
        await EnsureWithChildrenAsync(org);
        await EnsureWithChildrenAsync(newParent);

        // Prevent moving into own subtree
        if (newParent.Path.StartsWith(org.Path + "/") || newParent.Id == org.Id)
            throw new BusinessRuleException("Cannot move an organization into its own subtree.");

        var oldPath = org.Path;
        org.ParentId = newParent.Id;
        org.Level = newParent.Level + 1;
        org.Path = $"{newParent.Path}/{org.Code}";

        await query.UpdateAsync(org);
        await RecomputeSubtreePathsAsync(repo, oldPath, org.Path);

        _organizationResolver.InvalidateAll();

        l.I($"Organization moved: {org.Name} to {newParent.Path}");
        return ServiceActionResult<OrganizationItem>.OK(org.ToView());
    }

    private async Task EnsureWithChildrenAsync(Organization organization)
    {
        if (!await _adminScope.HasWithChildrenAsync(organization))
        {
            throw new ForbiddenException(
                $"You need access to '{organization.Name}' with its children to change the organizations below it.");
        }
    }

    /// <summary>Not filtered: every descendant must follow, also those the administrator cannot see.</summary>
    private async Task RecomputeSubtreePathsAsync(IQueryRepository repo, string oldPathPrefix, string newPathPrefix)
    {
        // Find all descendants whose path starts with the old prefix
        var descendants = await repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile)
            .ByPathPrefix(oldPathPrefix + "/")
            .Select()
            .ToListAsync();

        foreach (var descendant in descendants)
        {
            descendant.Path = newPathPrefix + descendant.Path.Substring(oldPathPrefix.Length);
            // Recompute level from path segments: /A/B/C → Level 2
            descendant.Level = descendant.Path.Count(c => c == '/') - 1;
        }

        if (descendants.Count > 0)
        {
            // Batch update
            foreach (var descendant in descendants)
            {
                var updateQuery = repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile);
                await updateQuery.UpdateAsync(descendant);
            }
        }
    }
}
