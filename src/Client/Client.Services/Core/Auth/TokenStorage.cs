using System.Text.Json;
using Microsoft.JSInterop;

namespace DevInstance.DevCoreApp.Client.Services.Core.Auth;

/// <summary>Persists the session across page reloads.</summary>
public interface ITokenStorage
{
    Task<AuthTokens?> LoadAsync();
    Task SaveAsync(AuthTokens tokens);
    Task ClearAsync();
}

/// <summary>
/// Browser <c>localStorage</c>. Chosen with JWT for both clients (docs/WasmMigrationPlan.md, D3):
/// tokens there are readable by script on the page, which the strict Content-Security-Policy and
/// short access-token lifetime are meant to contain.
/// </summary>
public sealed class BrowserTokenStorage : ITokenStorage
{
    private const string Key = "devcoreapp.auth";
    private readonly IJSRuntime js;

    public BrowserTokenStorage(IJSRuntime js) => this.js = js;

    private const string Persistent = "localStorage";
    private const string Session = "sessionStorage";

    public async Task<AuthTokens?> LoadAsync() => await LoadAsync(Persistent) ?? await LoadAsync(Session);

    private async Task<AuthTokens?> LoadAsync(string area)
    {
        try
        {
            var json = await js.InvokeAsync<string?>($"{area}.getItem", Key);
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<AuthTokens>(json);
        }
        catch (JsonException)
        {
            // Corrupt or from an older shape: treat as signed out.
            return null;
        }
    }

    public async Task SaveAsync(AuthTokens tokens)
    {
        await js.InvokeVoidAsync($"{(tokens.SessionOnly ? Session : Persistent)}.setItem", Key, JsonSerializer.Serialize(tokens));
        await js.InvokeVoidAsync($"{(tokens.SessionOnly ? Persistent : Session)}.removeItem", Key);
    }

    public async Task ClearAsync()
    {
        await js.InvokeVoidAsync($"{Persistent}.removeItem", Key);
        await js.InvokeVoidAsync($"{Session}.removeItem", Key);
    }
}
