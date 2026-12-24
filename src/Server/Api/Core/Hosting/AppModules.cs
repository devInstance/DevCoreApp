using System.Reflection;

namespace DevInstance.DevCoreApp.Server.Api.Core.Hosting;

public static class AppModules
{
    /// <summary>Creates every <see cref="IAppModule"/> in the assembly, in name order.</summary>
    public static IReadOnlyList<IAppModule> Find(Assembly assembly) => assembly.GetTypes()
        .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IAppModule).IsAssignableFrom(t))
        .OrderBy(t => t.FullName, StringComparer.Ordinal)
        .Select(t => (IAppModule)Activator.CreateInstance(t)!)
        .ToList();
}
