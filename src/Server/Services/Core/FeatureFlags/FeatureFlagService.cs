using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.LogScope;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace DevInstance.DevCoreApp.Server.Services.Core.FeatureFlags;

[BlazorService]
[BlazorServiceMock]
public class FeatureFlagService : IFeatureFlagService
{
    private const string CachePrefix = "featureflag:";
    private const string NamesCacheKey = "featureflags:names";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    private readonly IQueryRepositoryFactory? _repositoryFactory;
    private readonly IOperationContext? _operationContext;
    private readonly IMemoryCache? _cache;
    private readonly IScopeLog _log;

    public FeatureFlagService(IScopeManager logManager,
                              IQueryRepositoryFactory? repositoryFactory = null,
                              IOperationContext? operationContext = null,
                              IMemoryCache? cache = null)
    {
        _log = logManager.CreateLogger(this);
        _repositoryFactory = repositoryFactory;
        _operationContext = operationContext;
        _cache = cache;
    }

    public async Task<bool> IsEnabledAsync(string name)
    {
        using var l = _log.TraceScope();

        // In mock mode (no repository), all flags are disabled
        if (_repositoryFactory == null || _cache == null)
            return false;

        // One unit of work per call (UnitOfWork.md): flag checks run from many places in a request,
        // possibly concurrently, so they must not share the request's scoped context. A context
        // costs nothing until its first query, so a cache hit still opens no connection.
        await using var repo = _repositoryFactory.Create();

        return Evaluate(name, await LoadAsync(repo, _cache, name), await GetUserPublicIdAsync(repo));
    }

    public async Task<IReadOnlyList<string>> GetEnabledFlagsAsync()
    {
        using var l = _log.TraceScope();

        if (_repositoryFactory == null || _cache == null)
            return [];

        await using var repo = _repositoryFactory.Create();

        if (!_cache.TryGetValue(NamesCacheKey, out List<string>? names) || names == null)
        {
            names = await repo.GetFeatureFlagQuery(null!)
                .Select()
                .Select(f => f.Name)
                .Distinct()
                .ToListAsync();

            _cache.Set(NamesCacheKey, names, CacheDuration);
        }

        if (names.Count == 0)
            return [];

        var userPublicId = await GetUserPublicIdAsync(repo);
        var enabled = new List<string>();
        foreach (var name in names.OrderBy(n => n, StringComparer.Ordinal))
        {
            if (Evaluate(name, await LoadAsync(repo, _cache, name), userPublicId))
                enabled.Add(name);
        }
        return enabled;
    }

    private static async Task<List<FeatureFlag>> LoadAsync(IQueryRepository repo, IMemoryCache cache, string name)
    {
        var cacheKey = $"{CachePrefix}{name}";

        if (!cache.TryGetValue(cacheKey, out List<FeatureFlag>? flags))
        {
            flags = await repo.GetFeatureFlagQuery(null!)
                .ByNameForEvaluation(name)
                .Select()
                .ToListAsync();

            cache.Set(cacheKey, flags, CacheDuration);
        }

        return flags ?? [];
    }

    private async Task<string?> GetUserPublicIdAsync(IQueryRepository repo)
    {
        if (_operationContext?.UserId is not { } userId)
            return null;

        return await repo.GetUserProfilesQuery(null!)
            .Select()
            .Where(u => u.Id == userId)
            .Select(u => u.PublicId)
            .FirstOrDefaultAsync();
    }

    private bool Evaluate(string name, List<FeatureFlag> flags, string? currentUserPublicId)
    {
        if (flags.Count == 0)
            return false;

        var currentUserId = _operationContext?.UserId;
        var currentOrgId = _operationContext?.PrimaryOrganizationId;

        // 1. User allowlist check
        if (currentUserId.HasValue)
        {
            var userId = currentUserId.Value.ToString();
            foreach (var flag in flags)
            {
                if (flag.AllowedUsers != null &&
                    (flag.AllowedUsers.Contains(userId) ||
                     (!string.IsNullOrWhiteSpace(currentUserPublicId) && flag.AllowedUsers.Contains(currentUserPublicId))))
                {
                    return true;
                }
            }
        }

        // 2. Org-specific flag
        if (currentOrgId.HasValue)
        {
            var orgFlag = flags.FirstOrDefault(f => f.OrganizationId == currentOrgId.Value);
            if (orgFlag != null)
                return orgFlag.IsEnabled;
        }

        // 3. Global flag (OrganizationId == null)
        var globalFlag = flags.FirstOrDefault(f => f.OrganizationId == null);
        if (globalFlag == null)
            return false;

        if (!globalFlag.IsEnabled)
            return false;

        if (globalFlag.RolloutPercentage == null || globalFlag.RolloutPercentage >= 100)
            return globalFlag.IsEnabled;

        if (globalFlag.RolloutPercentage <= 0)
            return false;

        // 4. Percentage-based rollout (consistent per-user)
        if (!currentUserId.HasValue)
            return false;

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{currentUserId.Value}{name}"));
        var bucket = Math.Abs(BitConverter.ToInt32(hash, 0)) % 100;
        return bucket < globalFlag.RolloutPercentage.Value;
    }

    public void InvalidateCache(string name)
    {
        _cache?.Remove($"{CachePrefix}{name}");
        _cache?.Remove(NamesCacheKey);
    }
}
