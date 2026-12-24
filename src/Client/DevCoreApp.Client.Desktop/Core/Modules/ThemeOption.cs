namespace DevInstance.DevCoreApp.Client.Desktop.Core.Modules;

/// <param name="Name">Shown in the menu and saved on the server.</param>
/// <param name="Icon">Bootstrap Icons class.</param>
/// <param name="BootstrapMode">
/// For a product theme: the Bootstrap mode it builds on, "light" or "dark". The page then has
/// <c>data-app-theme="name in lower case"</c> for the product's styles.
/// </param>
public sealed record ThemeOption(string Name, string Icon, string? BootstrapMode = null);
