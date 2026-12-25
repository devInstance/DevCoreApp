using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.LogScope;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace DevInstance.DevCoreApp.Server.Services.Core.Authentication;

public class OrganizationContextResolver : IOrganizationContextResolver
{
    private readonly IQueryRepository _repository;
    private readonly IMemoryCache _cache;
    private readonly IScopeLog _log;

    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    /// <summary>Cancelled and replaced by <see cref="InvalidateAll"/>; every cached entry expires with it.</summary>
    private static CancellationTokenSource _treeChanged = new();

    public OrganizationContextResolver(
        IQueryRepository repository,
        IMemoryCache cache,
        IScopeManager logManager)
    {
        _repository = repository;
        _cache = cache;
        _log = logManager.CreateLogger(this);
    }

    public async Task<OrganizationContextResult> ResolveAsync(Guid userId)
    {
        var cacheKey = $"OrgContext:{userId}";

        if (_cache.TryGetValue<OrganizationContextResult>(cacheKey, out var cached))
        {
            return cached!;
        }

        // Taken before reading: a change during the reads then expires this result too.
        var options = new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheDuration };
        options.AddExpirationToken(new CancellationChangeToken(Volatile.Read(ref _treeChanged).Token));

        var assignments = await _repository.GetUserOrganizationQuery(null!)
            .ByUserId(userId)
            .IncludeOrganization()
            .Select()
            .ToListAsync();

        if (assignments.Count == 0)
        {
            var empty = new OrganizationContextResult();
            _cache.Set(cacheKey, empty, options);
            return empty;
        }

        var visibleIds = new HashSet<Guid>();
        Guid? primaryOrgId = null;

        foreach (var assignment in assignments)
        {
            if (assignment.Organization == null)
                continue;

            // Always include the directly assigned organization
            visibleIds.Add(assignment.OrganizationId);

            if (assignment.IsPrimary)
            {
                primaryOrgId = assignment.OrganizationId;
            }

            if (assignment.Scope == OrganizationAccessScope.WithChildren)
            {
                // Use materialized path to find all descendants
                var parentPath = assignment.Organization.Path;
                var pathPrefix = parentPath + "/";

                var descendantIds = await _repository.GetOrganizationsQuery(null!)
                    .ByPathPrefix(pathPrefix)
                    .Select()
                    .Select(o => o.Id)
                    .ToListAsync();

                foreach (var id in descendantIds)
                {
                    visibleIds.Add(id);
                }
            }
        }

        // If no assignment was marked IsPrimary, fall back to the first assignment
        primaryOrgId ??= assignments[0].OrganizationId;

        var result = new OrganizationContextResult
        {
            PrimaryOrganizationId = primaryOrgId,
            VisibleOrganizationIds = visibleIds
        };

        _cache.Set(cacheKey, result, options);

        return result;
    }

    public void InvalidateCache(Guid userId)
    {
        _cache.Remove($"OrgContext:{userId}");
    }

    public void InvalidateAll() => Interlocked.Exchange(ref _treeChanged, new CancellationTokenSource()).Cancel();
}
