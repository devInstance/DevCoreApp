using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.WebServiceToolkit.Database.Queries;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

/// <summary>Approved OAuth connections ("connected apps"), organization-scoped.</summary>
public interface IOAuthGrantQuery : IModelQuery<OAuthGrant, IOAuthGrantQuery>,
        IQSearchable<IOAuthGrantQuery>,
        IQPageable<IOAuthGrantQuery>,
        IQSortable<IOAuthGrantQuery>
{
    IQueryable<OAuthGrant> Select();

    /// <summary>Includes the client, the owner's profile and the organization, for display.</summary>
    IOAuthGrantQuery WithDetails();

    IOAuthGrantQuery ByPublicId(string id);

    IOAuthGrantQuery ByUserProfileId(Guid userProfileId);

    IOAuthGrantQuery ById(Guid id);

    /// <summary>One UPDATE of <c>LastUsedAt</c>, outside the audit trail; skipped when newer than <paramref name="notBefore"/>.</summary>
    Task TouchLastUsedAsync(Guid id, DateTime usedAt, DateTime notBefore);
}
