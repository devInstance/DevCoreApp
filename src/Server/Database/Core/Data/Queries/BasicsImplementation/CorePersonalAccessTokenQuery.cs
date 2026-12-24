using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

public class CorePersonalAccessTokenQuery : CoreDatabaseObjectQuery<PersonalAccessToken, CorePersonalAccessTokenQuery>, IPersonalAccessTokenQuery
{
    private CorePersonalAccessTokenQuery(IQueryable<PersonalAccessToken> q, IScopeManager logManager,
                         ITimeProvider timeProvider,
                         ApplicationDbContext dB,
                         UserProfile currentProfile)
        : base(q, logManager, timeProvider, dB, currentProfile)
    {
    }

    public CorePersonalAccessTokenQuery(IScopeManager logManager,
                            ITimeProvider timeProvider,
                            ApplicationDbContext dB,
                            UserProfile currentProfile)
        : base(logManager, timeProvider, dB, currentProfile)
    {
    }

    public IPersonalAccessTokenQuery ByPublicId(string id) => ByPublicIdHelper(id);

    public IPersonalAccessTokenQuery WithOwner()
    {
        currentQuery = currentQuery.Include(t => t.UserProfile);
        return this;
    }

    public IPersonalAccessTokenQuery ByTokenHash(string tokenHash)
    {
        currentQuery = from t in currentQuery
                       where t.TokenHash == tokenHash
                       select t;
        return this;
    }

    public IPersonalAccessTokenQuery ByUserProfileId(Guid userProfileId)
    {
        currentQuery = from t in currentQuery
                       where t.UserProfileId == userProfileId
                       select t;
        return this;
    }

    public async Task TouchLastUsedAsync(Guid id, DateTime usedAt, DateTime notBefore)
    {
        // ExecuteUpdate bypasses the change tracker and so the audit interceptor on purpose: a use
        // is not a change to the token, and auditing it would add a row per token per minute.
        await DB.Set<PersonalAccessToken>()
            .Where(t => t.Id == id && (t.LastUsedAt == null || t.LastUsedAt < notBefore))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.LastUsedAt, usedAt));
    }

    public IPersonalAccessTokenQuery Clone()
    {
        return new CorePersonalAccessTokenQuery(currentQuery, LogManager, TimeProvider, DB, CurrentProfile);
    }

    public IPersonalAccessTokenQuery Search(string search)
    {
        foreach (var term in SearchTokens.Split(search))
        {
            currentQuery = from t in currentQuery
                           where t.Name.ToLower().Contains(term) ||
                                 t.Prefix.ToLower().Contains(term) ||
                                 (t.UserProfile != null && (
                                     t.UserProfile.FirstName.ToLower().Contains(term) ||
                                     t.UserProfile.LastName.ToLower().Contains(term) ||
                                     t.UserProfile.Email.ToLower().Contains(term)))
                           select t;
        }
        return this;
    }

    public IPersonalAccessTokenQuery Skip(int value) => SkipHelper(value);

    public IPersonalAccessTokenQuery Take(int value) => TakeHelper(value);

    public IPersonalAccessTokenQuery SortBy(string column, bool isAsc)
    {
        IsAsc = isAsc;

        switch (column?.ToLowerInvariant())
        {
            case "name":
                currentQuery = isAsc ? currentQuery.OrderBy(t => t.Name) : currentQuery.OrderByDescending(t => t.Name);
                SortedBy = "name";
                break;
            case "owner":
                currentQuery = isAsc
                    ? currentQuery.OrderBy(t => t.UserProfile!.LastName).ThenBy(t => t.UserProfile!.FirstName)
                    : currentQuery.OrderByDescending(t => t.UserProfile!.LastName).ThenByDescending(t => t.UserProfile!.FirstName);
                SortedBy = "owner";
                break;
            case "expiresat":
                currentQuery = isAsc ? currentQuery.OrderBy(t => t.ExpiresAt) : currentQuery.OrderByDescending(t => t.ExpiresAt);
                SortedBy = "expiresat";
                break;
            case "usedat":
                currentQuery = isAsc ? currentQuery.OrderBy(t => t.LastUsedAt) : currentQuery.OrderByDescending(t => t.LastUsedAt);
                SortedBy = "usedat";
                break;
            case "createdate":
                currentQuery = isAsc ? currentQuery.OrderBy(t => t.CreateDate) : currentQuery.OrderByDescending(t => t.CreateDate);
                SortedBy = "createdate";
                break;
            default:
                throw new ArgumentException("Invalid column name");
        }

        return this;
    }
}
