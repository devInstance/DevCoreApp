using System;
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
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

/// <summary>
/// Issues, lists and revokes personal access tokens. A user acts only on their own tokens (the
/// <c>ByUserProfileId</c> filter); an administrator acts on every token the organization query filter
/// lets them see. The API enforces who may call which half.
/// </summary>
[BlazorService]
public class PersonalAccessTokenService : BaseService, IPersonalAccessTokenService, IPersonalAccessTokenAdminService
{
    private readonly IScopeLog log;
    private readonly IOperationContext operationContext;

    public PersonalAccessTokenService(IScopeManager logManager,
                                      ITimeProvider timeProvider,
                                      IQueryRepositoryFactory repositoryFactory,
                                      IAuthorizationContext authorizationContext,
                                      IOperationContext operationContext)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        this.operationContext = operationContext;
    }

    // ---------- Own tokens ----------

    public async Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetMyTokensAsync(
        int top, int page, string[]? sortBy = null, string? search = null)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        await using var repo = RepositoryFactory.Create();

        var query = repo.GetPersonalAccessTokenQuery(profile).ByUserProfileId(profile.Id);
        return ServiceActionResult<PagedList<PersonalAccessTokenItem>>.OK(await ListAsync(query, top, page, sortBy, search));
    }

    public async Task<ServiceActionResult<PersonalAccessTokenCreateResult>> CreateMyTokenAsync(PersonalAccessTokenCreateRequest request)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();

        var name = request?.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length < 2 || name.Length > 100)
        {
            throw new BadRequestException("Name must be 2 to 100 characters.", nameof(PersonalAccessTokenCreateRequest.Name));
        }
        if (request!.ExpiresInDays is < 1 or > 3650)
        {
            throw new BadRequestException("Expiration must be 1 to 3650 days, or none.", nameof(PersonalAccessTokenCreateRequest.ExpiresInDays));
        }

        // The token belongs to the organization the user is working in; OrganizationStampInterceptor
        // stamps it on insert, and throws without one — say why instead of failing with a 500.
        if (operationContext.PrimaryOrganizationId is null)
        {
            throw new BusinessRuleException("Your account is not assigned to an organization, so it cannot issue access tokens.");
        }

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetPersonalAccessTokenQuery(profile);

        var plainText = PersonalAccessTokenFormat.Generate();
        var now = TimeProvider.CurrentTime;

        var token = query.CreateNew();
        token.Name = name;
        token.TokenHash = PersonalAccessTokenFormat.Hash(plainText);
        token.Prefix = PersonalAccessTokenFormat.DisplayPrefix(plainText);
        token.UserProfileId = profile.Id;
        token.ExpiresAt = request.ExpiresInDays is int days ? now.AddDays(days) : null;

        await query.AddAsync(token);
        l.I($"Personal access token {token.PublicId} ({token.Prefix}) created for user {profile.Id}.");

        return ServiceActionResult<PersonalAccessTokenCreateResult>.OK(new PersonalAccessTokenCreateResult
        {
            Token = token.ToView(now),
            PlainTextToken = plainText
        });
    }

    public async Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeMyTokenAsync(string id)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        await using var repo = RepositoryFactory.Create();

        var query = repo.GetPersonalAccessTokenQuery(profile);
        var token = await query.Clone().ByUserProfileId(profile.Id).ByPublicId(id).Select().FirstOrDefaultAsync()
            ?? throw new RecordNotFoundException("Access token not found.");

        return ServiceActionResult<PersonalAccessTokenItem>.OK(await RevokeAsync(query, token, profile, l));
    }

    // ---------- Administration ----------

    public async Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetTokensAsync(
        int top, int page, string[]? sortBy = null, string? search = null)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        RequireOrganizationScope();
        await using var repo = RepositoryFactory.Create();

        var query = repo.GetPersonalAccessTokenQuery(profile).WithOwner();
        return ServiceActionResult<PagedList<PersonalAccessTokenItem>>.OK(await ListAsync(query, top, page, sortBy, search));
    }

    public async Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeTokenAsync(string id)
    {
        using var l = log.TraceScope();
        var profile = RequireProfile();
        RequireOrganizationScope();
        await using var repo = RepositoryFactory.Create();

        var query = repo.GetPersonalAccessTokenQuery(profile);
        var token = await query.Clone().WithOwner().ByPublicId(id).Select().FirstOrDefaultAsync()
            ?? throw new RecordNotFoundException("Access token not found.");

        return ServiceActionResult<PersonalAccessTokenItem>.OK(await RevokeAsync(query, token, profile, l));
    }

    // ---------- Helpers ----------

    private async Task<PagedList<PersonalAccessTokenItem>> ListAsync(
        IPersonalAccessTokenQuery query, int top, int page, string[]? sortBy, string? search)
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

        var now = TimeProvider.CurrentTime;
        return PagedList.Create(rows.Select(t => t.ToView(now)).ToArray(), total, top, page, sortBy, search);
    }

    private async Task<PersonalAccessTokenItem> RevokeAsync(
        IPersonalAccessTokenQuery query, PersonalAccessToken token, UserProfile revokedBy, IScopeLog l)
    {
        if (!token.RevokedAt.HasValue)
        {
            token.RevokedAt = TimeProvider.CurrentTime;
            token.RevokedById = revokedBy.Id;
            await query.UpdateAsync(token);
            l.I($"Personal access token {token.PublicId} ({token.Prefix}) of user {token.UserProfileId} revoked by user {revokedBy.Id}.");
        }

        return token.ToView(TimeProvider.CurrentTime);
    }

    private UserProfile RequireProfile() =>
        AuthorizationContext.CurrentProfile ?? throw new UnauthorizedException("Sign in to manage access tokens.");

    /// <summary>
    /// The organization filter is fail-open: with no visible organizations it filters nothing, so an
    /// administrator without an organization assignment would see every tenant's tokens. Refuse.
    /// </summary>
    private void RequireOrganizationScope()
    {
        if (operationContext.VisibleOrganizationIds.Count == 0)
        {
            throw new ForbiddenException("Your account is not assigned to an organization.");
        }
    }
}
