using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// Lists and revokes OAuth grants, the same two halves as <c>PersonalAccessTokenService</c>: a user acts
/// on their own (<c>ByUserProfileId</c>), an administrator on whatever the organization filter shows.
/// Revoking the grant is enough — the access-token validator refuses every token of a revoked grant.
/// </summary>
[BlazorService]
public class OAuthGrantService : BaseService, IOAuthGrantService, IOAuthGrantAdminService
{
    private readonly IScopeLog log;
    private readonly IOperationContext operationContext;

    public OAuthGrantService(IScopeManager logManager,
                             ITimeProvider timeProvider,
                             IQueryRepositoryFactory repositoryFactory,
                             IAuthorizationContext authorizationContext,
                             IOperationContext operationContext)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        this.operationContext = operationContext;
    }

    public async Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetMyGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        await using var repo = RepositoryFactory.Create();
        var query = repo.GetOAuthGrantQuery(profile).WithDetails().ByUserProfileId(profile.Id);
        return ServiceActionResult<PagedList<OAuthGrantItem>>.OK(await ListAsync(query, top, page, sortBy, search));
    }

    public async Task<ServiceActionResult<OAuthGrantItem>> RevokeMyGrantAsync(string id)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        await using var repo = RepositoryFactory.Create();
        var grant = await repo.GetOAuthGrantQuery(profile).WithDetails().ByUserProfileId(profile.Id).ByPublicId(id).Select().FirstOrDefaultAsync()
            ?? throw new RecordNotFoundException("Connected app not found.");
        return ServiceActionResult<OAuthGrantItem>.OK(await RevokeAsync(repo, grant, profile, l));
    }

    public async Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        RequireOrganizationScope();
        await using var repo = RepositoryFactory.Create();
        var query = repo.GetOAuthGrantQuery(profile).WithDetails();
        return ServiceActionResult<PagedList<OAuthGrantItem>>.OK(await ListAsync(query, top, page, sortBy, search));
    }

    public async Task<ServiceActionResult<OAuthGrantItem>> RevokeGrantAsync(string id)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        RequireOrganizationScope();
        await using var repo = RepositoryFactory.Create();
        var grant = await repo.GetOAuthGrantQuery(profile).WithDetails().ByPublicId(id).Select().FirstOrDefaultAsync()
            ?? throw new RecordNotFoundException("Connected app not found.");
        return ServiceActionResult<OAuthGrantItem>.OK(await RevokeAsync(repo, grant, profile, l));
    }

    private static async Task<PagedList<OAuthGrantItem>> ListAsync(IOAuthGrantQuery query, int top, int page, string[]? sortBy, string? search)
    {
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Search(search);
        }

        var sort = sortBy?.FirstOrDefault();
        query = !string.IsNullOrEmpty(sort)
            ? query.SortBy(sort.TrimStart('-'), !sort.StartsWith('-'))
            : query.SortBy("createdate", false);

        var total = await query.Clone().Select().CountAsync();
        var rows = await query.Paginate(top, page).Select().ToListAsync();
        return PagedList.Create(rows.Select(g => g.ToView()).ToArray(), total, top, page, sortBy, search);
    }

    private async Task<OAuthGrantItem> RevokeAsync(IQueryRepository repo, OAuthGrant grant, UserProfile revokedBy, IScopeLog l)
    {
        if (!grant.RevokedAt.HasValue)
        {
            var now = TimeProvider.CurrentTime;
            grant.RevokedAt = now;
            grant.RevokedById = revokedBy.Id;
            grant.UpdateDate = now;
            // Not the query's UpdateAsync: the grant was loaded with its client, owner and organization,
            // and DbSet.Update would mark all of them modified (and audit them).
            await repo.SaveChangesAsync();
            l.I($"OAuth grant {grant.PublicId} of user {grant.UserProfileId} revoked by user {revokedBy.Id}.");
        }
        return grant.ToView();
    }

    private UserProfile RequireProfile() =>
        AuthorizationContext.CurrentProfile ?? throw new UnauthorizedException("Sign in to manage connected apps.");

    /// <summary>The organization filter is fail-open; an administrator with no organization would see every tenant's grants.</summary>
    private void RequireOrganizationScope()
    {
        if (operationContext.VisibleOrganizationIds.Count == 0)
        {
            throw new ForbiddenException("Your account is not assigned to an organization.");
        }
    }
}
