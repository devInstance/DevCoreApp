using System.Net;
using System.Text.Json;
using System.Net.Http.Json;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.Authentication;

namespace DevInstance.DevCoreApp.Client.Services.Core.Auth;

/// <summary>
/// Exchanges the refresh token for a new pair (<c>POST api/auth/refresh</c>). Single-flight: when
/// several requests hit 401 together, one refresh runs and the others reuse its result — the
/// server rotates refresh tokens and treats reuse of an old one as theft, revoking every session.
/// </summary>
public sealed class TokenRefresher
{
    private readonly IHttpClientFactory httpFactory;
    private readonly AuthTokenStore store;
    private readonly SemaphoreSlim gate = new(1, 1);

    public TokenRefresher(IHttpClientFactory httpFactory, AuthTokenStore store)
    {
        this.httpFactory = httpFactory;
        this.store = store;
    }

    /// <summary>
    /// Returns a usable access token, or null when there is none right now: the session is gone
    /// (refresh rejected → signed out) or the server could not be reached (session kept).
    /// <paramref name="staleAccessToken"/> is the token that just failed; if another caller
    /// already replaced it, that newer token is returned without a second refresh.
    /// </summary>
    public async Task<string?> RefreshAsync(string? staleAccessToken)
    {
        await gate.WaitAsync();
        try
        {
            var current = await store.ReloadAsync();
            if (current == null)
            {
                return null;
            }

            if (staleAccessToken != null && current.AccessToken != staleAccessToken && !IsDue(current))
            {
                return current.AccessToken;
            }

            // A server that is down, restarting (IIS answers 502/503 while it recycles the app pool or
            // starts the app) or failing (5xx) leaves the session: the refresh token is still valid
            // when it comes back. Before, any of these signed the user out.
            JwtLoginResponse? body;
            try
            {
                var client = httpFactory.CreateClient(ApiClient.AuthHttpClientName);
                using var response = await client.PostAsJsonAsync("api/auth/refresh", new RefreshTokenRequest { RefreshToken = current.RefreshToken });
                if (IsTransient(response.StatusCode))
                {
                    return null;
                }
                body = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<JwtLoginResponse>() : null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
            {
                // Offline, timed out, or something other than the API answered (an IIS error page):
                // keep the session, fail only this request.
                return null;
            }

            if (body?.Succeeded != true || string.IsNullOrEmpty(body.AccessToken) || string.IsNullOrEmpty(body.RefreshToken))
            {
                // The server refuses the loser's (just rotated) token; the winner saves the new pair
                // when its answer arrives, which can be after ours.
                var latest = await FindSuccessorAsync(current.RefreshToken);
                if (latest != null)
                {
                    return latest.AccessToken;
                }
                await store.ClearAsync();
                return null;
            }

            await store.SetAsync(ToTokens(body) with { SessionOnly = current.SessionOnly }, signIn: false);
            return body.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// After a rejected refresh, how long to wait for a tab that won a concurrent refresh to save its
    /// new pair before concluding the session is gone. Settable for tests.
    /// </summary>
    public TimeSpan RaceSettleDelay { get; init; } = TimeSpan.FromSeconds(1.5);

    private async Task<AuthTokens?> FindSuccessorAsync(string sentRefreshToken)
    {
        var latest = await store.ReloadAsync();
        if (latest == null || latest.RefreshToken != sentRefreshToken)
        {
            return latest;
        }

        if (RaceSettleDelay > TimeSpan.Zero)
        {
            await Task.Delay(RaceSettleDelay);
            latest = await store.ReloadAsync();
        }

        return latest != null && latest.RefreshToken != sentRefreshToken ? latest : null;
    }

    private static bool IsDue(AuthTokens tokens) => tokens.ExpiresAtUtc - TimeSpan.FromSeconds(30) <= DateTime.UtcNow;

    /// <summary>Server-side trouble, not a verdict on the token.</summary>
    private static bool IsTransient(HttpStatusCode status) =>
        (int)status >= 500 || status == HttpStatusCode.RequestTimeout || status == HttpStatusCode.TooManyRequests;

    internal static AuthTokens ToTokens(JwtLoginResponse response) => new(
        response.AccessToken!,
        response.RefreshToken!,
        // ExpiresAt is UTC on the wire; a missing value is treated as already due for refresh.
        response.ExpiresAt?.ToUniversalTime() ?? DateTime.UtcNow);
}
