using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Permissions;

public static partial class PermissionDefinitions
{
    public static class Admin
    {
        public static class Users
        {
            public const string View = "Admin.Users.View";
            public const string Create = "Admin.Users.Create";
            public const string Edit = "Admin.Users.Edit";
            public const string Delete = "Admin.Users.Delete";
            public const string Impersonate = "Admin.Users.Impersonate";
        }

        public static class Roles
        {
            public const string View = "Admin.Roles.View";
            public const string Create = "Admin.Roles.Create";
            public const string Edit = "Admin.Roles.Edit";
            public const string Delete = "Admin.Roles.Delete";
        }

        public static class Settings
        {
            public const string View = "Admin.Settings.View";
            public const string Edit = "Admin.Settings.Edit";
        }

        public static class Organizations
        {
            public const string View = "Admin.Organizations.View";
            public const string Create = "Admin.Organizations.Create";
            public const string Edit = "Admin.Organizations.Edit";
            public const string Delete = "Admin.Organizations.Delete";
        }

        public static class FeatureFlags
        {
            public const string View = "Admin.FeatureFlags.View";
            public const string Create = "Admin.FeatureFlags.Create";
            public const string Edit = "Admin.FeatureFlags.Edit";
            public const string Delete = "Admin.FeatureFlags.Delete";
        }

        public static class ApiKeys
        {
            public const string View = "Admin.ApiKeys.View";
            public const string Create = "Admin.ApiKeys.Create";
            public const string Revoke = "Admin.ApiKeys.Revoke";
        }

        /// <summary>
        /// Every user manages their own personal access tokens with no permission; this is seeing and
        /// revoking other users' tokens in the organizations the administrator can see. Deliberately
        /// not a ".View" key: the User role is granted every ".View".
        /// </summary>
        public static class AccessTokens
        {
            public const string Manage = "Admin.AccessTokens.Manage";
        }

        public static class Webhooks
        {
            public const string View = "Admin.Webhooks.View";
            public const string Create = "Admin.Webhooks.Create";
            public const string Edit = "Admin.Webhooks.Edit";
            public const string Delete = "Admin.Webhooks.Delete";
        }
    }

    public static class System
    {
        public static class Jobs
        {
            public const string View = "System.Jobs.View";
            public const string Cancel = "System.Jobs.Cancel";
            public const string Retry = "System.Jobs.Retry";
        }

        public static class EmailLog
        {
            public const string View = "System.EmailLog.View";
            public const string Resend = "System.EmailLog.Resend";
        }

        public static class AuditLog
        {
            public const string View = "System.AuditLog.View";
        }
    }

    /// <summary>
    /// Every permission key: the constants in this class and in the product's <see cref="PermissionSetAttribute"/> classes.
    /// </summary>
    public static IReadOnlyList<string> GetAll() => All.Value.Keys.OrderBy(k => k).ToList();

    /// <summary>Whether a system role gets this permission when permissions are seeded. See <see cref="DefaultRolesAttribute"/>.</summary>
    public static bool IsGrantedByDefault(string key, string systemRole)
    {
        if (systemRole == "Owner")
            return true;

        return All.Value.TryGetValue(key, out var roles) && roles != null
            ? roles.Contains(systemRole)
            : systemRole == "Admin" || (systemRole == "User" && key.EndsWith(".View"));
    }

    // Key → the roles named by the nearest [DefaultRoles], or null when there is none.
    private static readonly Lazy<Dictionary<string, IReadOnlyList<string>?>> All = new(() => Collect(
        typeof(PermissionDefinitions).Assembly.GetTypes()
            .Where(t => t.IsDefined(typeof(PermissionSetAttribute), inherit: false))
            .Prepend(typeof(PermissionDefinitions))));

    private static Dictionary<string, IReadOnlyList<string>?> Collect(IEnumerable<global::System.Type> sets)
    {
        var result = new Dictionary<string, IReadOnlyList<string>?>();
        foreach (var set in sets)
        {
            Collect(set, null, result);
        }

        return result;
    }

    private static void Collect(global::System.Type type, IReadOnlyList<string>? inheritedRoles, Dictionary<string, IReadOnlyList<string>?> result)
    {
        var typeRoles = type.GetCustomAttribute<DefaultRolesAttribute>(inherit: false)?.Roles ?? inheritedRoles;

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (field.IsLiteral && field.FieldType == typeof(string))
            {
                result.Add((string)field.GetRawConstantValue()!, field.GetCustomAttribute<DefaultRolesAttribute>()?.Roles ?? typeRoles);
            }
        }

        foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.Static))
        {
            Collect(nested, typeRoles, result);
        }
    }
}
