using System.Globalization;
using DevInstance.DevCoreApp.Shared.Model.Core.Localization;

namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

/// <summary>
/// The language this page runs in. Chosen once, before the app starts, because Blazor WebAssembly loads language
/// resources only then: the one cached in the browser, else the browser's own, else English. The signed-in
/// user's saved language wins over all of them; it arrives with <c>api/me</c>, and if it differs the page reloads once.
/// </summary>
public sealed class ClientLanguage
{
    private readonly ILanguageStorage storage;

    public ClientLanguage(SupportedLanguages supported, ILanguageStorage storage)
    {
        Supported = supported;
        this.storage = storage;
    }

    public SupportedLanguages Supported { get; }

    public string Current { get; private set; } = SupportedLanguages.Default;

    /// <summary>The server's texts and those in the code are English, so in English they are shown as they are.</summary>
    public static bool IsEnglish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";

    /// <summary>Call between <c>builder.Build()</c> and <c>host.RunAsync()</c>.</summary>
    public async Task InitializeAsync()
    {
        if (Supported.HasChoice)
        {
            Current = Supported.Find(await storage.LoadAsync())
                ?? Supported.Match(await storage.GetBrowserLanguagesAsync())
                ?? SupportedLanguages.Default;
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo(Current);
            await storage.SetDocumentLanguageAsync(Current);
        }

        // An English-only product keeps the browser's date and number formats, but must not pick up
        // translations just because the browser is in that language. (CurrentCulture itself is no use here:
        // a value set in an async method is gone when the method returns.)
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(Current);
    }

    /// <summary>Applies the signed-in user's saved language. Does nothing without one, or if it is no longer supported.</summary>
    public async Task ApplySavedAsync(string? saved)
    {
        if (Supported.HasChoice && Supported.Find(saved) is { } language)
        {
            await SwitchAsync(language);
        }
    }

    /// <summary>Caches the language and, if the page runs in another one, reloads it.</summary>
    public async Task SwitchAsync(string language)
    {
        if (await storage.LoadAsync() != language)
        {
            await storage.SaveAsync(language);
        }

        // A browser that does not keep the value would reload forever.
        if (language != Current && await storage.LoadAsync() == language)
        {
            await storage.ReloadPageAsync();
        }
    }
}
