using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

public class CoreOAuthClientQuery : CoreDatabaseObjectQuery<OAuthClient, CoreOAuthClientQuery>, IOAuthClientQuery
{
    private CoreOAuthClientQuery(IQueryable<OAuthClient> q, IScopeManager logManager, ITimeProvider timeProvider,
                                 ApplicationDbContext dB, UserProfile currentProfile)
        : base(q, logManager, timeProvider, dB, currentProfile)
    {
    }

    public CoreOAuthClientQuery(IScopeManager logManager, ITimeProvider timeProvider,
                                ApplicationDbContext dB, UserProfile currentProfile)
        : base(logManager, timeProvider, dB, currentProfile)
    {
    }

    public IOAuthClientQuery ByPublicId(string id) => ByPublicIdHelper(id);

    public IOAuthClientQuery ByClientId(string clientId)
    {
        currentQuery = currentQuery.Where(c => c.ClientId == clientId);
        return this;
    }

    public async Task TouchLastUsedAsync(Guid id, DateTime usedAt, DateTime notBefore)
    {
        await DB.Set<OAuthClient>()
            .Where(c => c.Id == id && (c.LastUsedAt == null || c.LastUsedAt < notBefore))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastUsedAt, usedAt));
    }

    public async Task<int> DeleteAbandonedAsync(DateTime createdBefore, DateTime lastUsedBefore)
    {
        var grants = DB.Set<OAuthGrant>().IgnoreQueryFilters();
        return await DB.Set<OAuthClient>()
            .Where(c => (c.LastUsedAt == null && c.CreateDate < createdBefore)
                     || (c.LastUsedAt != null && c.LastUsedAt < lastUsedBefore
                         && !grants.Any(g => g.OAuthClientId == c.Id && g.RevokedAt == null)))
            .ExecuteDeleteAsync();
    }

    public IOAuthClientQuery Clone() => new CoreOAuthClientQuery(currentQuery, LogManager, TimeProvider, DB, CurrentProfile);
}
