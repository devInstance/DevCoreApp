using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.WebServiceToolkit.Database.Queries;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

/// <summary>Registered OAuth clients. No organization filter applies (see <see cref="OAuthClient"/>).</summary>
public interface IOAuthClientQuery : IModelQuery<OAuthClient, IOAuthClientQuery>
{
    IQueryable<OAuthClient> Select();

    IOAuthClientQuery ByPublicId(string id);

    IOAuthClientQuery ByClientId(string clientId);

    /// <summary>One UPDATE of <c>LastUsedAt</c>, outside the audit trail; skipped when newer than <paramref name="notBefore"/>.</summary>
    Task TouchLastUsedAsync(Guid id, DateTime usedAt, DateTime notBefore);

    /// <summary>
    /// Deletes registrations that never got a token (<c>LastUsedAt</c> null) and were created before
    /// <paramref name="createdBefore"/>, or were last used before <paramref name="lastUsedBefore"/> and
    /// have no live grant. Returns the number deleted.
    /// </summary>
    Task<int> DeleteAbandonedAsync(DateTime createdBefore, DateTime lastUsedBefore);
}
