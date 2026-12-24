using System;
using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Permissions;

/// <summary>
/// The system roles that get a permission, besides Owner, which gets every permission. Put it on a constant or on
/// a class around it; the nearest one wins. Without it, Admin gets the permission and User gets it when it
/// ends in <c>.View</c>. <c>[DefaultRoles]</c> with no roles leaves it to Owner alone.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Class, Inherited = false)]
public sealed class DefaultRolesAttribute(params string[] roles) : Attribute
{
    public IReadOnlyList<string> Roles { get; } = roles;
}
