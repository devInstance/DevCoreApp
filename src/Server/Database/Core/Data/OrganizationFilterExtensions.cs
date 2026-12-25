using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;
using System.Linq;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data;

public static class OrganizationFilterExtensions
{
    /// <summary>Rows without an organization are returned only by an unrestricted filter.</summary>
    public static IQueryable<T> OfOrganizations<T>(this IQueryable<T> query, OrganizationFilter filter)
        where T : class, IOptionallyOrganizationScoped
    {
        if (filter.IsUnrestricted)
            return query;

        var ids = filter.OrganizationIds;
        return query.Where(e => e.OrganizationId != null && ids.Contains(e.OrganizationId.Value));
    }
}
