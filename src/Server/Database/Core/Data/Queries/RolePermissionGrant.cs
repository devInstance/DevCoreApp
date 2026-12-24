using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

/// <summary>
/// A single role-grants-permission pairing, carrying the granting role's name.
/// Used to explain WHY a permission is effective (e.g. the admin "effective permissions" screen).
/// </summary>
public record RolePermissionGrant(Guid PermissionId, string? RoleName);
