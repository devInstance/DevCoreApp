namespace DevInstance.DevCoreApp.Server.Api.Core.Hosting;

/// <summary>
/// A product's hook into the host. Put a class that implements it under <c>App/</c>; <c>Program</c> finds it, so
/// <c>Program.cs</c> stays shared. It needs a parameterless constructor. See docs/ExtensionPoints.md.
/// </summary>
public interface IAppModule
{
    /// <summary>
    /// Runs after the shared registrations, so it can also replace one. Register seeders, task handlers, import
    /// handlers, options and HTTP clients here; <c>[BlazorService]</c> classes are found without it.
    /// </summary>
    void AddServices(WebApplicationBuilder builder) { }

    /// <summary>Runs after the shared endpoints and before the client fallbacks. Controllers need no mapping.</summary>
    void MapEndpoints(WebApplication app) { }
}
