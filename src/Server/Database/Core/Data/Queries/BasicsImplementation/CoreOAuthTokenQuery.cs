using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

public class CoreOAuthTokenQuery : CoreDatabaseObjectQuery<OAuthToken, CoreOAuthTokenQuery>, IOAuthTokenQuery
{
    private CoreOAuthTokenQuery(IQueryable<OAuthToken> q, IScopeManager logManager, ITimeProvider timeProvider,
                                ApplicationDbContext dB, UserProfile currentProfile)
        : base(q, logManager, timeProvider, dB, currentProfile)
    {
    }

    public CoreOAuthTokenQuery(IScopeManager logManager, ITimeProvider timeProvider,
                               ApplicationDbContext dB, UserProfile currentProfile)
        : base(logManager, timeProvider, dB, currentProfile)
    {
    }

    public IOAuthTokenQuery ByPublicId(string id) => ByPublicIdHelper(id);

    public IOAuthTokenQuery WithGrant()
    {
        currentQuery = currentQuery
            .Include(t => t.OAuthGrant).ThenInclude(g => g!.OAuthClient)
            .Include(t => t.OAuthGrant).ThenInclude(g => g!.UserProfile);
        return this;
    }

    public IOAuthTokenQuery ByTokenHash(string tokenHash)
    {
        currentQuery = currentQuery.Where(t => t.TokenHash == tokenHash);
        return this;
    }

    public IOAuthTokenQuery ByGrantId(Guid grantId)
    {
        currentQuery = currentQuery.Where(t => t.OAuthGrantId == grantId);
        return this;
    }

    public async Task<int> DeleteExpiredAsync(DateTime before)
    {
        return await DB.Set<OAuthToken>().IgnoreQueryFilters()
            .Where(t => t.ExpiresAt < before)
            .ExecuteDeleteAsync();
    }

    public IOAuthTokenQuery Clone() => new CoreOAuthTokenQuery(currentQuery, LogManager, TimeProvider, DB, CurrentProfile);
}
