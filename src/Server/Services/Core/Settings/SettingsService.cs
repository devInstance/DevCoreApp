using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.LogScope;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using DevInstance.BlazorToolkit.Services;

namespace DevInstance.DevCoreApp.Server.Services.Core.Settings;

[BlazorService]
[BlazorServiceMock]
public class SettingsService : ISettingsService, ISettingsActionService, ISettingsCacheInvalidator
{
    private const string CachePrefix = "settings:";
    private const string CacheVersionPrefix = "settings-version:";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    private readonly IQueryRepositoryFactory _repositoryFactory;
    private readonly IOperationContext _operationContext;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMemoryCache _cache;
    private readonly IScopeLog _log;

    public SettingsService(
        IScopeManager logManager,
        IQueryRepositoryFactory repositoryFactory,
        IOperationContext operationContext,
        IHttpContextAccessor httpContextAccessor,
        UserManager<ApplicationUser> userManager,
        IMemoryCache cache)
    {
        _log = logManager.CreateLogger(this);
        _repositoryFactory = repositoryFactory;
        _operationContext = operationContext;
        _httpContextAccessor = httpContextAccessor;
        _userManager = userManager;
        _cache = cache;
    }

    public Task<T?> GetAsync<T>(string category, string key) => GetAsync<T>(category, key, ResolveContext());

    // An empty context matches no user, organization or tenant row, which leaves the system one.
    public Task<T?> GetSystemAsync<T>(string category, string key) => GetAsync<T>(category, key, default(SettingsContext));

    public Task<T?> GetForUserAsync<T>(string category, string key, Guid userId) =>
        GetAsync<T>(category, key, new SettingsContext { UserId = userId });

    private async Task<T?> GetAsync<T>(string category, string key, SettingsContext context)
    {
        using var l = _log.TraceScope();

        var cacheKey = BuildCacheKey(category, key, context);

        if (_cache.TryGetValue(cacheKey, out object? cached))
        {
            return cached is T typed ? typed : default;
        }

        var setting = await ResolveSettingAsync(category, key, context);

        if (setting == null)
        {
            _cache.Set(cacheKey, (object?)null, CacheDuration);
            return default;
        }

        var value = DeserializeValue<T>(setting.Value, setting.ValueType);
        _cache.Set(cacheKey, value, CacheDuration);
        return value;
    }

    public async Task SetAsync<T>(string category, string key, T value)
    {
        var context = ResolveContext();
        await SetAsync(category, key, value, context.TenantId, context.OrganizationId, context.UserId);
    }

    public async Task SetAsync<T>(string category, string key, T value, Guid? tenantId, Guid? organizationId, Guid? userId)
    {
        using var l = _log.TraceScope();

        var serializedValue = SerializeValue(value);
        var valueType = InferValueType<T>();

        // One unit of work per operation (UnitOfWork.md): read → update/insert share this context.
        await using var repo = _repositoryFactory.Create();

        var existing = await repo.GetSettingsQuery(null!)
            .ByCategoryAndKey(category, key)
            .ByTenantId(tenantId)
            .ByOrganizationId(organizationId)
            .ByUserId(userId)
            .Select()
            .FirstOrDefaultAsync();

        if (existing != null)
        {
            existing.Value = serializedValue;
            existing.ValueType = valueType;
            await repo.GetSettingsQuery(null!).UpdateAsync(existing);
        }
        else
        {
            var settingsQuery = repo.GetSettingsQuery(null!);
            var setting = settingsQuery.CreateNew();
            setting.TenantId = tenantId;
            setting.OrganizationId = organizationId;
            setting.UserId = userId;
            setting.Category = category;
            setting.Key = key;
            setting.Value = serializedValue;
            setting.ValueType = valueType;
            await settingsQuery.AddAsync(setting);
        }

        Invalidate(category, key);

        l.I($"Setting saved: {category}.{key}");
    }

    public async Task<Dictionary<string, object?>> GetAllForCategoryAsync(string category)
    {
        using var l = _log.TraceScope();

        var context = ResolveContext();

        // Load all settings for this category; PickMostSpecific selects the right tier per key.
        await using var repo = _repositoryFactory.Create();
        var allSettings = await repo.GetSettingsQuery(null!)
            .ByCategory(category)
            .Select()
            .ToListAsync();

        // Group by key, pick the most specific tier per key
        var result = new Dictionary<string, object?>();

        var grouped = allSettings.GroupBy(s => s.Key);
        foreach (var group in grouped)
        {
            var resolved = PickMostSpecific(group, context);
            if (resolved != null)
            {
                result[group.Key] = DeserializeValue<object>(resolved.Value, resolved.ValueType);
            }
        }

        return result;
    }

    /// <summary>
    /// Resolves the current user/org context from the HTTP request.
    /// Tenant-level settings remain reserved for future expansion.
    /// </summary>
    private SettingsContext ResolveContext()
    {
        Guid? applicationUserId = null;
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var userIdString = _userManager.GetUserId(httpContext.User);
            if (!string.IsNullOrEmpty(userIdString) && Guid.TryParse(userIdString, out var parsed))
            {
                applicationUserId = parsed;
            }
        }

        return new SettingsContext
        {
            UserId = applicationUserId,
            OrganizationId = _operationContext?.PrimaryOrganizationId,
            TenantId = null,
        };
    }

    /// <summary>
    /// Queries the database for a single setting, trying tiers in order:
    /// User → Organization → System. Tenant remains unused until context
    /// resolution is implemented.
    /// </summary>
    private async Task<Setting?> ResolveSettingAsync(string category, string key, SettingsContext context)
    {
        await using var repo = _repositoryFactory.Create();
        var candidates = await repo.GetSettingsQuery(null!)
            .ByCategoryAndKey(category, key)
            .Select()
            .ToListAsync();

        return PickMostSpecific(candidates, context);
    }

    /// <summary>
    /// From a set of candidate settings for the same key, pick the most specific tier.
    /// Priority: User (1) → Organization (2) → Tenant (3) → System (4).
    /// Tenant is currently only relevant for explicit writes, not implicit resolution.
    /// </summary>
    private static Setting? PickMostSpecific(IEnumerable<Setting> candidates, SettingsContext context)
    {
        Setting? userLevel = null;
        Setting? orgLevel = null;
        Setting? tenantLevel = null;
        Setting? systemLevel = null;

        foreach (var s in candidates)
        {
            if (s.UserId != null && context.UserId != null && s.UserId == context.UserId)
                userLevel = s;
            else if (s.OrganizationId != null && context.OrganizationId != null && s.OrganizationId == context.OrganizationId)
                orgLevel = s;
            else if (s.TenantId != null && context.TenantId != null && s.TenantId == context.TenantId)
                tenantLevel = s;
            else if (s.TenantId == null && s.OrganizationId == null && s.UserId == null)
                systemLevel = s;
        }

        return userLevel ?? orgLevel ?? tenantLevel ?? systemLevel;
    }

    private static T? DeserializeValue<T>(string json, string valueType)
    {
        if (string.IsNullOrEmpty(json))
            return default;

        return valueType switch
        {
            "string" => (T)(object)json.Trim('"'),
            "int" when typeof(T) == typeof(int) || typeof(T) == typeof(object) =>
                int.TryParse(json, out var i) ? (T)(object)i : default,
            "bool" when typeof(T) == typeof(bool) || typeof(T) == typeof(object) =>
                bool.TryParse(json, out var b) ? (T)(object)b : default,
            _ => JsonSerializer.Deserialize<T>(json),
        };
    }

    private static string SerializeValue<T>(T value)
    {
        if (value is string s)
            return JsonSerializer.Serialize(s);

        return JsonSerializer.Serialize(value);
    }

    private static string InferValueType<T>()
    {
        var type = typeof(T);
        if (type == typeof(string)) return "string";
        if (type == typeof(int)) return "int";
        if (type == typeof(bool)) return "bool";
        return "json";
    }

    private string BuildCacheKey(string category, string key, SettingsContext context)
    {
        return $"{CachePrefix}{category}:{key}:v={GetCacheVersion(category, key)}:u={context.UserId}:o={context.OrganizationId}:t={context.TenantId}";
    }

    public void Invalidate(string category, string key)
    {
        var versionKey = BuildCacheVersionKey(category, key);
        var currentVersion = GetCacheVersion(category, key);
        _cache.Set(versionKey, currentVersion + 1);
    }

    private static string BuildCacheVersionKey(string category, string key)
    {
        return $"{CacheVersionPrefix}{category}:{key}";
    }

    private int GetCacheVersion(string category, string key)
    {
        var versionKey = BuildCacheVersionKey(category, key);
        if (_cache.TryGetValue<int>(versionKey, out var version))
        {
            return version;
        }

        _cache.Set(versionKey, 0);
        return 0;
    }

    async Task<ServiceActionResult<T?>> ISettingsActionService.GetAsync<T>(string category, string key) where T : default
    {
        try
        {
            return ServiceActionResult<T?>.OK(await GetAsync<T>(category, key));
        }
        catch(Exception ex)
        {
            _log.E(ex);
            return ServiceActionResult<T?>.Failed("An error occurred while retrieving the setting.");
        }
    }

    async Task<ServiceActionResult<T?>> ISettingsActionService.SetAsync<T>(string category, string key, T value) where T : default
    {
        try
        {
            await SetAsync<T>(category, key, value);
            return ServiceActionResult<T?>.OK(value);
        }
        catch (Exception ex)
        {
            _log.E(ex);
            return ServiceActionResult<T?>.Failed("An error occurred while retrieving the setting.");
        }
    }

    private struct SettingsContext
    {
        public Guid? UserId;
        public Guid? OrganizationId;
        public Guid? TenantId;
    }
}
