namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

/// <summary>What <see cref="ClientLanguage"/> needs from the browser.</summary>
public interface ILanguageStorage
{
    Task<string?> LoadAsync();
    Task SaveAsync(string language);

    /// <summary>The languages of the browser, in order of preference.</summary>
    Task<string[]> GetBrowserLanguagesAsync();

    /// <summary>Sets <c>lang</c> on the <c>html</c> element.</summary>
    Task SetDocumentLanguageAsync(string language);

    Task ReloadPageAsync();
}
