using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.WebServiceToolkit.Database.Queries;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

/// <summary>Pending, approved and redeemed <c>/oauth/authorize</c> requests. No organization filter applies.</summary>
public interface IOAuthAuthorizationRequestQuery : IModelQuery<OAuthAuthorizationRequest, IOAuthAuthorizationRequestQuery>
{
    IQueryable<OAuthAuthorizationRequest> Select();

    IOAuthAuthorizationRequestQuery ByPublicId(string id);

    IOAuthAuthorizationRequestQuery WithClient();

    IOAuthAuthorizationRequestQuery ByCodeHash(string codeHash);

    /// <summary>Deletes requests that expired before <paramref name="before"/> and whose code (if any) did too.</summary>
    Task<int> DeleteExpiredAsync(DateTime before);
}
