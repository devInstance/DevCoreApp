using System.Net;
using System.Net.Http.Headers;

namespace DevInstance.DevCoreApp.Client.Services.Core.Auth;

/// <summary>
/// Attaches the bearer token to every <c>/api</c> request. Refreshes first when the token is about
/// to expire, and on a 401 refreshes once and replays the request.
/// </summary>
public sealed class AuthTokenHandler : DelegatingHandler
{
    /// <summary>Refresh this long before expiry so a request does not race the deadline.</summary>
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(30);

    private readonly AuthTokenStore store;
    private readonly TokenRefresher refresher;

    public AuthTokenHandler(AuthTokenStore store, TokenRefresher refresher)
    {
        this.store = store;
        this.refresher = refresher;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var tokens = await store.GetAsync();
        if (tokens == null)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var accessToken = tokens.AccessToken;
        if (tokens.ExpiresAtUtc - RefreshMargin <= DateTime.UtcNow)
        {
            // Send the old token anyway: the request fails on its own terms and the session survives.
            accessToken = await refresher.RefreshAsync(accessToken) ?? store.Current?.AccessToken;
        }

        // The body may have to be sent twice; buffer it before the first attempt consumes it.
        if (request.Content != null)
        {
            await request.Content.LoadIntoBufferAsync(cancellationToken);
        }

        SetBearer(request, accessToken);
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized || accessToken == null)
        {
            return response;
        }

        var refreshed = await refresher.RefreshAsync(accessToken);
        if (refreshed == null)
        {
            // The session is still stored, so the server could not be reached. A 401 would send the
            // page to the login screen; report the outage instead and let the user try again.
            if (store.Current != null)
            {
                response.Dispose();
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    RequestMessage = request,
                    ReasonPhrase = "The server could not be reached. Try again."
                };
            }
            return response;
        }

        response.Dispose();
        var retry = await CloneAsync(request);
        SetBearer(retry, refreshed);
        var retryResponse = await base.SendAsync(retry, cancellationToken);
        if (retryResponse.StatusCode == HttpStatusCode.Unauthorized)
        {
            // A token issued a moment ago was rejected too: the session is unusable. Sign out, or the
            // app keeps "signed in" state and the login page bounces straight back to this request.
            await store.ClearAsync();
        }

        return retryResponse;
    }

    private static void SetBearer(HttpRequestMessage request, string? accessToken) =>
        request.Headers.Authorization = accessToken == null ? null : new AuthenticationHeaderValue("Bearer", accessToken);

    private static async Task<HttpRequestMessage> CloneAsync(HttpRequestMessage request)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version };
        foreach (var header in request.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (request.Content != null)
        {
            var content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync());
            foreach (var header in request.Content.Headers)
            {
                content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
            clone.Content = content;
        }

        return clone;
    }
}
