namespace DevInstance.DevCoreApp.Client.Desktop.Core.Modules;

/// <summary>
/// A product's hook into the Desktop client. Put a class that implements it under <c>App/</c>; <c>Program</c> finds
/// it. It needs a parameterless constructor. See docs/ExtensionPoints.md.
/// </summary>
public interface IDesktopModule
{
    /// <summary>Runs after the shared registrations. <c>[BlazorService]</c> classes are found without it.</summary>
    void AddServices(IServiceCollection services) { }

    void Configure(DesktopExtensions ui) { }
}
