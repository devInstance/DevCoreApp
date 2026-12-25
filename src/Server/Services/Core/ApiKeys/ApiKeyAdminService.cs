using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Shared.Model.Core.ApiKeys;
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
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.ApiKeys;

[BlazorService]
public class ApiKeyAdminService : BaseService, IApiKeyAdminService
{
    private IScopeLog log;
    private readonly IAdminScope _adminScope;
    private readonly IApiKeyPermissionSnapshotService permissionSnapshotService;
    private readonly IPermissionService permissionService;

    public ApiKeyAdminService(IScopeManager logManager,
                               ITimeProvider timeProvider,
                              IQueryRepositoryFactory repositoryFactory,
                               IAuthorizationContext authorizationContext,
                               IApiKeyPermissionSnapshotService permissionSnapshotService,
                               IPermissionService permissionService,
                               IAdminScope adminScope)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        _adminScope = adminScope;
        this.permissionSnapshotService = permissionSnapshotService;
        this.permissionService = permissionService;
    }

    public async Task<ServiceActionResult<PagedList<ApiKeyItem>>> GetKeysAsync(
        int top, int page, string[]? sortBy = null, string? search = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetApiKeyQuery(AuthorizationContext.CurrentProfile)
            .OfOrganizations(await _adminScope.GetFilterAsync());

        if (!string.IsNullOrEmpty(search))
            query = query.Search(search);

        var sortField = sortBy?.FirstOrDefault()?.TrimStart('-');
        var isAsc = sortBy?.FirstOrDefault()?.StartsWith("-") != true;

        query = !string.IsNullOrEmpty(sortField)
            ? query.SortBy(sortField, isAsc)
            : query.SortBy("createdate", false);

        var totalCount = await query.Clone().Select().CountAsync();
        var keys = await query.Paginate(top, page).Select()
            .Include(ak => ak.CreatedBy)
            .Include(ak => ak.Organization)
            .ToListAsync();

        var items = keys.Select(ak => ak.ToView()).ToArray();

        var modelList = PagedList.Create(items, totalCount, top, page, sortBy, search);
        return ServiceActionResult<PagedList<ApiKeyItem>>.OK(modelList);
    }

    public async Task<ServiceActionResult<ApiKeyCreateResult>> CreateKeyAsync(ApiKeyItem item)
    {
        using var l = log.TraceScope();

        // Generate the plain-text key: dca_ prefix + 40 random hex chars
        var randomBytes = RandomNumberGenerator.GetBytes(20);
        var plainTextKey = "dca_" + Convert.ToHexStringLower(randomBytes);
        var prefix = plainTextKey[..8];
        var keyHash = HashKey(plainTextKey);

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetApiKeyQuery(AuthorizationContext.CurrentProfile);
        var apiKey = query.CreateNew();
        apiKey.ToRecord(item);
        apiKey.Scopes = await ResolveScopesAsync(item.Scopes);
        apiKey.OrganizationId = await _adminScope.ResolveOrganizationIdAsync(item.OrganizationId);
        apiKey.KeyHash = keyHash;
        apiKey.Prefix = prefix;
        apiKey.CreatedById = AuthorizationContext.CurrentProfile.Id;

        await query.AddAsync(apiKey);
        l.I($"API key created: {apiKey.Name} ({prefix})");

        var result = new ApiKeyCreateResult
        {
            Key = (await LoadKeyAsync(repo, apiKey.PublicId)).ToView(),
            PlainTextKey = plainTextKey
        };

        return ServiceActionResult<ApiKeyCreateResult>.OK(result);
    }

    public async Task<ServiceActionResult<bool>> RevokeKeyAsync(string id)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetApiKeyQuery(AuthorizationContext.CurrentProfile);
        var apiKey = await query.ByPublicId(id)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select().FirstOrDefaultAsync();

        if (apiKey == null)
            throw new RecordNotFoundException("API key not found.");

        if (apiKey.IsRevoked)
            throw new BadRequestException("API key is already revoked.");

        apiKey.IsRevoked = true;
        apiKey.RevokedAt = TimeProvider.CurrentTime;

        await query.UpdateAsync(apiKey);
        l.I($"API key revoked: {apiKey.Name} ({apiKey.Prefix})");

        return ServiceActionResult<bool>.OK(true);
    }

    internal static string HashKey(string plainTextKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(plainTextKey));
        return Convert.ToHexStringLower(bytes);
    }

    private async Task<List<string>> ResolveScopesAsync(List<string>? requestedScopes)
    {
        // At run time a key never exceeds its owner's current permissions. Checked here too, so that a scope
        // the owner lacks today does not start to work when the owner gets the permission, and a request
        // signed with a limited key cannot create a stronger one.
        var own = await permissionService.GetEffectivePermissionsAsync();

        if (requestedScopes != null && requestedScopes.Count > 0)
        {
            var scopes = requestedScopes
                .Where(scope => !string.IsNullOrWhiteSpace(scope))
                .Select(scope => scope.Trim())
                .Distinct(StringComparer.Ordinal)
                .OrderBy(scope => scope, StringComparer.Ordinal)
                .ToList();

            var missing = scopes.Where(scope => !own.Contains(scope)).ToList();
            if (missing.Count > 0)
                throw new ForbiddenException($"You cannot give a key permissions that you do not have: {string.Join(", ", missing)}.");

            return scopes;
        }

        var snapshot = await permissionSnapshotService.GetEffectivePermissionsAsync(AuthorizationContext.CurrentProfile.Id);
        return snapshot.Where(own.Contains).ToList();
    }

    private async Task<Database.Core.Models.ApiKey> LoadKeyAsync(IQueryRepository repo, string publicId)
    {
        return await repo.GetApiKeyQuery(AuthorizationContext.CurrentProfile)
            .ByPublicId(publicId)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select()
            .Include(ak => ak.CreatedBy)
            .Include(ak => ak.Organization)
            .FirstAsync();
    }
}
