using System;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Permissions;

/// <summary>
/// Marks a product's static class of permission constants, laid out like <see cref="PermissionDefinitions"/>.
/// <see cref="PermissionDefinitions.GetAll"/> then includes its keys, so they are seeded like the shared ones.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PermissionSetAttribute : Attribute;
