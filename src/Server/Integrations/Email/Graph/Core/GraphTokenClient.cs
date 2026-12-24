// Copyright (c) DevInstance LLC. All rights reserved.

using System.Net.Http.Json;
using System.Text.Json.Serialization;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Talks to the Entra ID v2.0 OAuth endpoints.
/// <para>
/// Hand-rolled against the token endpoint rather than layered on MSAL: MSAL exists to cache and
/// broker tokens on behalf of a signed-in user, whereas this integration owns the refresh token
/// itself, stores it through <c>IMailCredentialStore</c>, and needs the raw exchange. Adding MSAL
/// would mean two components believing they own token lifetime.
/// </para>
/// </summary>
internal sealed class GraphTokenClient
{
    private readonly GraphMailSettings settings;
    private readonly IHttpClientFactory httpClientFactory;

    public const string HttpClientName = "GraphMailToken";

    public GraphTokenClient(GraphMailSettings settings, IHttpClientFactory httpClientFactory)
    {
        this.settings = settings;
        this.httpClientFactory = httpClientFactory;
    }

    public Uri BuildAuthorizationUrl(MailAuthorizationRequest request)
    {
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = settings.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = request.RedirectUri,
            ["response_mode"] = "query",
            ["scope"] = string.Join(' ', settings.Scopes),
            ["state"] = request.State,

            // Forces the account chooser even when the browser already has a session. Without it a
            // user with a signed-in personal account silently connects the wrong mailbox.
            ["prompt"] = "select_account"
        };

        if (!string.IsNullOrWhiteSpace(request.LoginHint))
        {
            query["login_hint"] = request.LoginHint;
        }

        if (!string.IsNullOrWhiteSpace(request.CodeChallenge))
        {
            // S256 only. Entra accepts "plain" but it defeats the point, and there is no provider
            // in play that lacks SHA-256 support.
            query["code_challenge"] = request.CodeChallenge;
            query["code_challenge_method"] = "S256";
        }

        var encoded = string.Join('&', query
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));

        return new Uri($"{settings.AuthorizeEndpoint}?{encoded}");
    }

    public Task<MailTokenSet> ExchangeCodeAsync(
        string code, string redirectUri, string? codeVerifier, CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = settings.ClientId,
            ["client_secret"] = settings.ClientSecret,
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["scope"] = string.Join(' ', settings.Scopes)
        };

        if (!string.IsNullOrWhiteSpace(codeVerifier))
        {
            form["code_verifier"] = codeVerifier;
        }

        return PostAsync(form, cancellationToken);
    }

    public Task<MailTokenSet> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
        => PostAsync(new Dictionary<string, string>
        {
            ["client_id"] = settings.ClientId,
            ["client_secret"] = settings.ClientSecret,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["scope"] = string.Join(' ', settings.Scopes)
        }, cancellationToken);

    private async Task<MailTokenSet> PostAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);

        using var response = await client
            .PostAsync(settings.TokenEndpoint, new FormUrlEncodedContent(form), cancellationToken)
            .ConfigureAwait(false);

        var payload = await response.Content
            .ReadFromJsonAsync<TokenResponse>(cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode || payload?.AccessToken is null)
        {
            var description = payload?.ErrorDescription ?? payload?.Error ?? $"HTTP {(int)response.StatusCode}";

            // invalid_grant is the terminal case: the refresh token was revoked, expired, or the
            // user changed their password. Retrying cannot fix it, so it must not be reported as a
            // transient fault or the sync loop will burn its whole retry budget on it.
            if (string.Equals(payload?.Error, "invalid_grant", StringComparison.OrdinalIgnoreCase))
            {
                throw new MailAuthorizationRequiredException(
                    $"Microsoft rejected the stored credential and the mailbox must be reconnected: {description}");
            }

            throw new MailProviderException($"Microsoft token request failed: {description}");
        }

        return new MailTokenSet
        {
            AccessToken = payload.AccessToken,

            // Entra omits refresh_token on some refreshes. Null here means "keep the one you have"
            // — the credential store must not overwrite a good token with null.
            RefreshToken = payload.RefreshToken,

            // Subtract nothing here; callers refresh on a margin. ExpiresIn is seconds from now.
            ExpiresAtUtc = DateTime.UtcNow.AddSeconds(payload.ExpiresIn > 0 ? payload.ExpiresIn : 3600),
            Scopes = payload.Scope
        };
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; set; }

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonPropertyName("scope")]
        public string? Scope { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }

        [JsonPropertyName("error_description")]
        public string? ErrorDescription { get; set; }
    }
}
