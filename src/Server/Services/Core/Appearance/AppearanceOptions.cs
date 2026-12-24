namespace DevInstance.DevCoreApp.Server.Services.Core.Appearance;

/// <summary>Product themes, besides Light, Dark and System. Add them with <c>Configure&lt;AppearanceOptions&gt;</c>.</summary>
public class AppearanceOptions
{
    public List<string> ProductThemes { get; } = [];
}
