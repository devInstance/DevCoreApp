using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Settings;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Services.Core.Appearance;

[BlazorService]
public class ThemeService : IThemeService
{
    private const string Category = "Appearance";
    private const string Key = "Theme";
    private const string DefaultTheme = "System";

    private readonly List<string> _validThemes;

    private readonly ISettingsService _settingsService;
    private readonly IScopeLog _log;

    public ThemeService(IScopeManager logManager, ISettingsService settingsService, IOptions<AppearanceOptions> options)
    {
        _log = logManager.CreateLogger(this);
        _settingsService = settingsService;
        _validThemes = ["Light", "Dark", "System", .. options.Value.ProductThemes];
    }

    public async Task<ServiceActionResult<string>> GetUserThemeAsync()
    {
        using var l = _log.TraceScope();

        var theme = await _settingsService.GetAsync<string>(Category, Key);
        var resolved = string.IsNullOrEmpty(theme) ? DefaultTheme : theme;

        l.I($"User theme preference: {resolved}");
        return ServiceActionResult<string>.OK(resolved);
    }

    public async Task<ServiceActionResult<string>> SetUserThemeAsync(string theme)
    {
        using var l = _log.TraceScope();

        // Also normalizes the casing.
        var normalized = _validThemes.FirstOrDefault(t => t.Equals(theme, StringComparison.OrdinalIgnoreCase))
            ?? throw new BadRequestException($"Invalid theme '{theme}'. Valid values: {string.Join(", ", _validThemes)}.");

        await _settingsService.SetAsync(Category, Key, normalized);

        l.I($"User theme set to: {normalized}");
        return ServiceActionResult<string>.OK(normalized);
    }
}
