using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.WebServiceToolkit.Database.Queries;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

/// <summary>Access and refresh tokens of OAuth grants, organization-scoped.</summary>
public interface IOAuthTokenQuery : IModelQuery<OAuthToken, IOAuthTokenQuery>
{
    IQueryable<OAuthToken> Select();

    IOAuthTokenQuery ByPublicId(string id);

    /// <summary>Includes the grant and, through it, the client and the owner's profile.</summary>
    IOAuthTokenQuery WithGrant();

    IOAuthTokenQuery ByTokenHash(string tokenHash);

    IOAuthTokenQuery ByGrantId(Guid grantId);

    /// <summary>Deletes tokens that expired before <paramref name="before"/>. Returns the number deleted.</summary>
    Task<int> DeleteExpiredAsync(DateTime before);
}
