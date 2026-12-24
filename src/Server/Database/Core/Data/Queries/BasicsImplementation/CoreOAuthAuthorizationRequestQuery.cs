using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

public class CoreOAuthAuthorizationRequestQuery
    : CoreDatabaseObjectQuery<OAuthAuthorizationRequest, CoreOAuthAuthorizationRequestQuery>, IOAuthAuthorizationRequestQuery
{
    private CoreOAuthAuthorizationRequestQuery(IQueryable<OAuthAuthorizationRequest> q, IScopeManager logManager,
                                               ITimeProvider timeProvider, ApplicationDbContext dB, UserProfile currentProfile)
        : base(q, logManager, timeProvider, dB, currentProfile)
    {
    }

    public CoreOAuthAuthorizationRequestQuery(IScopeManager logManager, ITimeProvider timeProvider,
                                              ApplicationDbContext dB, UserProfile currentProfile)
        : base(logManager, timeProvider, dB, currentProfile)
    {
    }

    public IOAuthAuthorizationRequestQuery ByPublicId(string id) => ByPublicIdHelper(id);

    public IOAuthAuthorizationRequestQuery WithClient()
    {
        currentQuery = currentQuery.Include(r => r.OAuthClient);
        return this;
    }

    public IOAuthAuthorizationRequestQuery ByCodeHash(string codeHash)
    {
        currentQuery = currentQuery.Where(r => r.CodeHash == codeHash);
        return this;
    }

    public async Task<int> DeleteExpiredAsync(DateTime before)
    {
        return await DB.Set<OAuthAuthorizationRequest>()
            .Where(r => r.ExpiresAt < before && (r.CodeExpiresAt == null || r.CodeExpiresAt < before))
            .ExecuteDeleteAsync();
    }

    public IOAuthAuthorizationRequestQuery Clone() =>
        new CoreOAuthAuthorizationRequestQuery(currentQuery, LogManager, TimeProvider, DB, CurrentProfile);
}
