using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

public class CoreOAuthGrantQuery : CoreDatabaseObjectQuery<OAuthGrant, CoreOAuthGrantQuery>, IOAuthGrantQuery
{
    private CoreOAuthGrantQuery(IQueryable<OAuthGrant> q, IScopeManager logManager, ITimeProvider timeProvider,
                                ApplicationDbContext dB, UserProfile currentProfile)
        : base(q, logManager, timeProvider, dB, currentProfile)
    {
    }

    public CoreOAuthGrantQuery(IScopeManager logManager, ITimeProvider timeProvider,
                               ApplicationDbContext dB, UserProfile currentProfile)
        : base(logManager, timeProvider, dB, currentProfile)
    {
    }

    public IOAuthGrantQuery ByPublicId(string id) => ByPublicIdHelper(id);

    public IOAuthGrantQuery WithDetails()
    {
        currentQuery = currentQuery
            .Include(g => g.OAuthClient)
            .Include(g => g.UserProfile)
            .Include(g => g.Organization);
        return this;
    }

    public IOAuthGrantQuery ByUserProfileId(Guid userProfileId)
    {
        currentQuery = currentQuery.Where(g => g.UserProfileId == userProfileId);
        return this;
    }

    public IOAuthGrantQuery ById(Guid id)
    {
        currentQuery = currentQuery.Where(g => g.Id == id);
        return this;
    }

    public async Task TouchLastUsedAsync(Guid id, DateTime usedAt, DateTime notBefore)
    {
        // ExecuteUpdate bypasses the change tracker and so the audit interceptor on purpose: a use is
        // not a change to the grant.
        await DB.Set<OAuthGrant>()
            .Where(g => g.Id == id && (g.LastUsedAt == null || g.LastUsedAt < notBefore))
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.LastUsedAt, usedAt));
    }

    public IOAuthGrantQuery Clone() => new CoreOAuthGrantQuery(currentQuery, LogManager, TimeProvider, DB, CurrentProfile);

    public IOAuthGrantQuery Search(string search)
    {
        foreach (var term in SearchTokens.Split(search))
        {
            currentQuery = from g in currentQuery
                           where (g.OAuthClient != null && g.OAuthClient.ClientName.ToLower().Contains(term)) ||
                                 (g.UserProfile != null && (
                                     g.UserProfile.FirstName.ToLower().Contains(term) ||
                                     g.UserProfile.LastName.ToLower().Contains(term) ||
                                     g.UserProfile.Email.ToLower().Contains(term)))
                           select g;
        }
        return this;
    }

    public IOAuthGrantQuery Skip(int value) => SkipHelper(value);

    public IOAuthGrantQuery Take(int value) => TakeHelper(value);

    public IOAuthGrantQuery SortBy(string column, bool isAsc)
    {
        IsAsc = isAsc;

        switch (column?.ToLowerInvariant())
        {
            case "client":
                currentQuery = isAsc ? currentQuery.OrderBy(g => g.OAuthClient!.ClientName) : currentQuery.OrderByDescending(g => g.OAuthClient!.ClientName);
                SortedBy = "client";
                break;
            case "owner":
                currentQuery = isAsc
                    ? currentQuery.OrderBy(g => g.UserProfile!.LastName).ThenBy(g => g.UserProfile!.FirstName)
                    : currentQuery.OrderByDescending(g => g.UserProfile!.LastName).ThenByDescending(g => g.UserProfile!.FirstName);
                SortedBy = "owner";
                break;
            case "usedat":
                currentQuery = isAsc ? currentQuery.OrderBy(g => g.LastUsedAt) : currentQuery.OrderByDescending(g => g.LastUsedAt);
                SortedBy = "usedat";
                break;
            case "createdate":
                currentQuery = isAsc ? currentQuery.OrderBy(g => g.CreateDate) : currentQuery.OrderByDescending(g => g.CreateDate);
                SortedBy = "createdate";
                break;
            default:
                throw new ArgumentException("Invalid column name");
        }

        return this;
    }
}
