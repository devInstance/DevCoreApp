using System.Reflection;

namespace DevInstance.DevCoreApp.Client.Desktop.Core.Modules;

public static class DesktopModules
{
    /// <summary>Runs every <see cref="IDesktopModule"/> in the assembly and registers the result.</summary>
    public static IServiceCollection AddDesktopModules(this IServiceCollection services, Assembly assembly)
    {
        var ui = new DesktopExtensions();
        var modules = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IDesktopModule).IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);

        foreach (var type in modules)
        {
            var module = (IDesktopModule)Activator.CreateInstance(type)!;
            module.AddServices(services);
            module.Configure(ui);
        }

        return services.AddSingleton(ui);
    }
}
