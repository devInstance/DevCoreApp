using System;

namespace DevInstance.DevCoreApp.Server.Database.Core.Models.Base;

/// <summary>
/// An entity that may belong to an organization. A row without one belongs to the whole installation and
/// is for system administrators only. There is no global query filter and no stamping: system code reads
/// these tables without a user, so each administration query applies <c>OfOrganizations</c> itself.
/// Use <see cref="IOrganizationScoped"/> for business entities.
/// </summary>
public interface IOptionallyOrganizationScoped
{
    Guid? OrganizationId { get; }
}
