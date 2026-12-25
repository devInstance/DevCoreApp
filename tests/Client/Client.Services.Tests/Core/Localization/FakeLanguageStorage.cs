using DevInstance.DevCoreApp.Client.Services.Core.Localization;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core.Localization;

public sealed class FakeLanguageStorage : ILanguageStorage
{
    public string? Cached { get; set; }
    public string[] Browser { get; set; } = [];
    public bool Forgets { get; set; }
    public string? Document { get; private set; }
    public int Reloads { get; private set; }

    public Task<string?> LoadAsync() => Task.FromResult(Cached);

    public Task SaveAsync(string language)
    {
        Cached = Forgets ? Cached : language;
        return Task.CompletedTask;
    }

    public Task<string[]> GetBrowserLanguagesAsync() => Task.FromResult(Browser);

    public Task SetDocumentLanguageAsync(string language)
    {
        Document = language;
        return Task.CompletedTask;
    }

    public Task ReloadPageAsync()
    {
        Reloads++;
        return Task.CompletedTask;
    }
}
