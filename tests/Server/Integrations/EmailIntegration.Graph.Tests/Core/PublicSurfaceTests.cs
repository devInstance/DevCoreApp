// Copyright (c) DevInstance LLC. All rights reserved.

using System.Reflection;
using Xunit;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;
using DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Tests.Core;

/// <summary>
/// Enforces the vendor boundary mechanically.
/// <para>
/// "No Graph types in the adapter's public surface" is the kind of rule that holds until someone
/// adds a convenient overload. Reviewing for it is unreliable; failing the build is not.
/// </para>
/// </summary>
public class PublicSurfaceTests
{
    private static readonly Assembly Adapter = typeof(GraphMailProvider).Assembly;

    private static bool IsVendorType(Type? type)
    {
        if (type is null)
        {
            return false;
        }

        // Unwrap Task<T>, Nullable<T>, IReadOnlyList<T> and friends — a Graph type hidden inside a
        // generic argument leaks just as thoroughly as a bare one.
        if (type.IsGenericType)
        {
            if (type.GetGenericArguments().Any(IsVendorType))
            {
                return true;
            }
        }

        if (type.HasElementType && IsVendorType(type.GetElementType()))
        {
            return true;
        }

        var ns = type.Namespace ?? string.Empty;
        return ns.StartsWith("Microsoft.Graph", StringComparison.Ordinal)
               || ns.StartsWith("Microsoft.Kiota", StringComparison.Ordinal);
    }

    public static IEnumerable<object[]> PublicTypes()
        => Adapter.GetExportedTypes().Select(t => new object[] { t });

    [Theory]
    [MemberData(nameof(PublicTypes))]
    public void no_public_member_exposes_a_graph_or_kiota_type(Type type)
    {
        var offenders = new List<string>();

        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (IsVendorType(method.ReturnType))
            {
                offenders.Add($"{type.Name}.{method.Name} returns {method.ReturnType}");
            }

            foreach (var parameter in method.GetParameters().Where(p => IsVendorType(p.ParameterType)))
            {
                offenders.Add($"{type.Name}.{method.Name} takes {parameter.ParameterType}");
            }
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                     .Where(p => IsVendorType(p.PropertyType)))
        {
            offenders.Add($"{type.Name}.{property.Name} is {property.PropertyType}");
        }

        foreach (var constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            foreach (var parameter in constructor.GetParameters().Where(p => IsVendorType(p.ParameterType)))
            {
                offenders.Add($"{type.Name} constructor takes {parameter.ParameterType}");
            }
        }

        Assert.True(offenders.Count == 0,
            "Graph/Kiota types must not appear in the adapter's public surface: " + string.Join("; ", offenders));
    }

    [Fact]
    public void the_public_surface_stays_deliberately_small()
    {
        // Only the provider and its factory are public; mapping, the client seam, the cursor and
        // the retry policy are internal. If this list grows, something that should have stayed an
        // implementation detail has escaped.
        var exported = Adapter.GetExportedTypes().Select(t => t.Name).OrderBy(n => n).ToArray();

        Assert.Equal(
            new[] { "ConfigurationExtensions", "GraphMailProvider", "GraphMailProviderFactory" },
            exported);
    }
}
