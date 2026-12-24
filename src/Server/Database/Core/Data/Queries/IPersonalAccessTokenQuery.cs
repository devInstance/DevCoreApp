using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.WebServiceToolkit.Database.Queries;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

public interface IPersonalAccessTokenQuery : IModelQuery<PersonalAccessToken, IPersonalAccessTokenQuery>,
        IQSearchable<IPersonalAccessTokenQuery>,
        IQPageable<IPersonalAccessTokenQuery>,
        IQSortable<IPersonalAccessTokenQuery>
{
    IQueryable<PersonalAccessToken> Select();

    /// <summary>Includes the owner's profile, for display and for authentication.</summary>
    IPersonalAccessTokenQuery WithOwner();

    IPersonalAccessTokenQuery ByTokenHash(string tokenHash);
    IPersonalAccessTokenQuery ByUserProfileId(Guid userProfileId);

    /// <summary>
    /// Records a use without loading the row or touching the audit trail: one UPDATE of
    /// <c>LastUsedAt</c>, skipped when the stored value is newer than <paramref name="notBefore"/>.
    /// </summary>
    Task TouchLastUsedAsync(Guid id, DateTime usedAt, DateTime notBefore);
}
