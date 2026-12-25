using System;
using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data;

/// <summary>
/// The organizations an administration query may return rows of. For tables that have no global query
/// filter because sign-in, settings resolution or background work reads them without a user:
/// users, organizations, and every <see cref="Models.Base.IOptionallyOrganizationScoped"/> entity.
/// </summary>
public sealed class OrganizationFilter
{
    private readonly IReadOnlySet<Guid> organizationIds;

    private OrganizationFilter(bool isUnrestricted, IReadOnlySet<Guid> organizationIds)
    {
        IsUnrestricted = isUnrestricted;
        this.organizationIds = organizationIds;
    }

    /// <summary>Every row, including rows without an organization. For system administrators only.</summary>
    public static OrganizationFilter Unrestricted { get; } = new(true, new HashSet<Guid>());

    /// <summary>Only rows of these organizations. An empty set returns nothing.</summary>
    public static OrganizationFilter Only(IEnumerable<Guid> organizationIds) => new(false, new HashSet<Guid>(organizationIds));

    public bool IsUnrestricted { get; }

    /// <summary>Meaningful only when <see cref="IsUnrestricted"/> is false.</summary>
    public IReadOnlySet<Guid> OrganizationIds => organizationIds;

    public bool Includes(Guid? organizationId) =>
        IsUnrestricted || (organizationId is { } id && organizationIds.Contains(id));
}
