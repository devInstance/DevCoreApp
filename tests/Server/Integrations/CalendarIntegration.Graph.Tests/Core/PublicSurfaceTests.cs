// Copyright (c) DevInstance LLC. All rights reserved.

using System.Reflection;
using Xunit;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Tests.Core;

/// <summary>
/// Enforces the vendor boundary mechanically — no Graph/Kiota type in the adapter's public surface.
/// Reviewing for it is unreliable; failing the build is not.
/// </summary>
public class PublicSurfaceTests
{
    private static readonly Assembly Adapter = typeof(GraphCalendarProvider).Assembly;

    private static bool IsVendorType(Type? type)
    {
        if (type is null)
        {
            return false;
        }

        if (type.IsGenericType && type.GetGenericArguments().Any(IsVendorType))
        {
            return true;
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
        // Only the provider and its factory are public; mapping, the client seam, the retry policy
        // and the expired-cursor signal are internal.
        var exported = Adapter.GetExportedTypes().Select(t => t.Name).OrderBy(n => n).ToArray();

        Assert.Equal(
            new[] { "ConfigurationExtensions", "GraphCalendarProvider", "GraphCalendarProviderFactory" },
            exported);
    }
}
