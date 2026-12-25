using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Shared.Model.Core.Settings;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.Settings;

[BlazorService]
public class SettingsAdminService : BaseService, ISettingsAdminService
{
    private readonly ISettingsCacheInvalidator _cacheInvalidator;
    private IScopeLog log;
    private readonly IAdminScope _adminScope;
    private readonly IOperationContext _operationContext;

    public SettingsAdminService(IScopeManager logManager,
                                ITimeProvider timeProvider,
                              IQueryRepositoryFactory repositoryFactory,
                                IAuthorizationContext authorizationContext,
                                ISettingsCacheInvalidator cacheInvalidator,
                                IOperationContext operationContext,
                                IAdminScope adminScope)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        _adminScope = adminScope;
        _cacheInvalidator = cacheInvalidator;
        _operationContext = operationContext;
    }

    public async Task<ServiceActionResult<List<SettingItem>>> GetAllByScopeAsync(
        string scope, string? organizationId = null, string? search = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetSettingsQuery(AuthorizationContext.CurrentProfile);

        switch (scope)
        {
            case "System":
                await _adminScope.EnsureSystemAdministratorAsync("System settings are for system administrators only.");
                query = query.SystemOnly();
                break;
            case "Organization":
                // Without an id: the settings of every organization the administrator can see.
                query = query.OfOrganizations(await _adminScope.GetFilterAsync()).ByUserId(null);
                if (!string.IsNullOrEmpty(organizationId))
                {
                    query = query.ByOrganizationId(await ResolveOrganizationIdAsync(repo, organizationId));
                }
                break;
            case "Tenant":
            case "User":
                throw new BadRequestException($"The {scope} settings scope is not exposed in the admin UI yet.");
            default:
                throw new BadRequestException("Unsupported settings scope.");
        }

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Search(search);
        }

        query = query.SortBy("category", true);

        var settings = await query.Select().ToListAsync();

        // Post-filter for Organization scope without specific org: only include org-scoped
        if (scope == "Organization" && string.IsNullOrEmpty(organizationId))
        {
            settings = settings.Where(s => s.OrganizationId != null).ToList();
        }

        var items = settings.Select(s =>
        {
            var item = s.ToView();
            // Resolve organization name if org-scoped
            if (s.Organization != null)
            {
                item.OrganizationName = s.Organization.Name;
            }
            return item;
        }).ToList();

        return ServiceActionResult<List<SettingItem>>.OK(items);
    }

    public async Task<ServiceActionResult<SettingItem>> UpdateSettingAsync(string id, string newValue)
    {
        using var l = log.TraceScope();

        if (!Guid.TryParse(id, out var guid))
        {
            throw new BadRequestException("Invalid setting ID.");
        }

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetSettingsQuery(AuthorizationContext.CurrentProfile);
        var setting = await query.ByPublicId(id).Select().FirstOrDefaultAsync();

        if (setting == null || !await CanEditAsync(setting))
        {
            throw new RecordNotFoundException("Setting not found.");
        }

        if (!(setting.IsSensitive && newValue == string.Empty))
        {
            setting.Value = newValue;
        }
        await query.UpdateAsync(setting);
        _cacheInvalidator.Invalidate(setting.Category, setting.Key);

        l.I($"Setting updated: {setting.Category}.{setting.Key}");

        return ServiceActionResult<SettingItem>.OK(setting.ToView());
    }

    public async Task<ServiceActionResult<SettingItem>> CreateSettingAsync(SettingItem item)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetSettingsQuery(AuthorizationContext.CurrentProfile);
        var setting = query.CreateNew();

        setting.Category = item.Category;
        setting.Key = item.Key;
        setting.Value = item.Value;
        setting.ValueType = item.ValueType;
        setting.Description = item.Description;
        setting.IsSensitive = item.IsSensitive;

        switch (item.Scope)
        {
            case "Organization":
                setting.OrganizationId = string.IsNullOrEmpty(item.OrganizationId)
                    ? _operationContext.PrimaryOrganizationId
                        ?? throw new BusinessRuleException("Your account is not assigned to an organization.")
                    : await ResolveOrganizationIdAsync(repo, item.OrganizationId);
                break;
            case "Tenant":
            case "User":
                throw new BadRequestException($"The {item.Scope} settings scope is not exposed in the admin UI yet.");
            case "System":
            default:
                await _adminScope.EnsureSystemAdministratorAsync("System settings are for system administrators only.");
                // All scope FKs remain null
                break;
        }

        await query.AddAsync(setting);
        _cacheInvalidator.Invalidate(setting.Category, setting.Key);

        l.I($"Setting created: {setting.Category}.{setting.Key} at scope {item.Scope}");

        return ServiceActionResult<SettingItem>.OK(setting.ToView());
    }

    public async Task<ServiceActionResult<bool>> DeleteSettingAsync(string id)
    {
        using var l = log.TraceScope();

        if (!Guid.TryParse(id, out var guid))
        {
            throw new BadRequestException("Invalid setting ID.");
        }

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetSettingsQuery(AuthorizationContext.CurrentProfile);
        var setting = await query.ByPublicId(id).Select().FirstOrDefaultAsync();

        if (setting == null || !await CanEditAsync(setting))
        {
            throw new RecordNotFoundException("Setting not found.");
        }

        var cacheCategory = setting.Category;
        var cacheKey = setting.Key;
        await query.RemoveAsync(setting);
        _cacheInvalidator.Invalidate(cacheCategory, cacheKey);

        l.I($"Setting deleted: {cacheCategory}.{cacheKey}");

        return ServiceActionResult<bool>.OK(true);
    }

    /// <summary>
    /// An organization's own setting, for an administrator who sees that organization. Everything else
    /// (system, tenant and user values) is for system administrators.
    /// </summary>
    private async Task<bool> CanEditAsync(Setting setting) =>
        await _adminScope.IsSystemAdministratorAsync()
        || (setting.UserId == null && (await _adminScope.GetFilterAsync()).Includes(setting.OrganizationId));

    /// <summary>The settings API identifies an organization by its internal id.</summary>
    private async Task<Guid> ResolveOrganizationIdAsync(IQueryRepository repo, string organizationId)
    {
        if (Guid.TryParse(organizationId, out var id)
            && await repo.GetOrganizationsQuery(AuthorizationContext.CurrentProfile)
                .OfOrganizations(await _adminScope.GetFilterAsync())
                .Select()
                .AnyAsync(o => o.Id == id))
        {
            return id;
        }

        throw new RecordNotFoundException("Organization not found.");
    }
}
