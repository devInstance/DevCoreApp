namespace DevInstance.DevCoreApp.Client.Desktop.Core.Modules;

/// <summary>What the product adds to the shared layout. Every type is a Razor component without parameters, unless noted.</summary>
public sealed class DesktopExtensions
{
    /// <summary>Navigation above the Administration group.</summary>
    public List<Type> Navigation { get; } = [];

    /// <summary>Links at the end of the Administration group.</summary>
    public List<Type> AdministrationLinks { get; } = [];

    /// <summary><c>li</c> items in the user menu, below Profile.</summary>
    public List<Type> UserMenu { get; } = [];

    /// <summary>Cards on the organization page, each with an <c>OrganizationId</c> string parameter.</summary>
    public List<Type> OrganizationSettings { get; } = [];

    /// <summary>Shown at "/" instead of the welcome page.</summary>
    public Type? Home { get; set; }

    /// <summary>Whether the Administration group starts closed, for products with a long menu.</summary>
    public bool CollapseAdministration { get; set; }

    /// <summary>Extra themes. Also add their names to <c>AppearanceOptions</c> on the server.</summary>
    public List<ThemeOption> Themes { get; } = [];
}
