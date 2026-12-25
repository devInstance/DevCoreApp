using Microsoft.JSInterop;

namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

/// <summary>Browser <c>localStorage</c>, shared by both clients because they have the same origin.</summary>
public sealed class BrowserLanguageStorage : ILanguageStorage
{
    private const string Key = "language-preference";
    private readonly IJSRuntime js;

    public BrowserLanguageStorage(IJSRuntime js) => this.js = js;

    public async Task<string?> LoadAsync() => await js.InvokeAsync<string?>("localStorage.getItem", Key);

    public async Task SaveAsync(string language) => await js.InvokeVoidAsync("localStorage.setItem", Key, language);

    public async Task<string[]> GetBrowserLanguagesAsync() => await js.GetValueAsync<string[]?>("navigator.languages") ?? [];

    public async Task SetDocumentLanguageAsync(string language) => await js.SetValueAsync("document.documentElement.lang", language);

    public async Task ReloadPageAsync() => await js.InvokeVoidAsync("location.reload");
}
