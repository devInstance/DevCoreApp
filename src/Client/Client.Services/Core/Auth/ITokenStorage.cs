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
