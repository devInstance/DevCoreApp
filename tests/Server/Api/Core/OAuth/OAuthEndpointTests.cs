#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Api.Core.OAuth;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static DevInstance.DevCoreApp.Server.Tests.Core.OAuth.OAuthTestHost;

namespace DevInstance.DevCoreApp.Server.Tests.Core.OAuth;

/// <summary>
/// The OAuth protocol endpoints over HTTP (docs/mcp-oauth-plan.md §4.3): discovery documents,
/// registration, the authorization redirect and its two kinds of error, the token and revocation
/// endpoints with both ways of sending client credentials, rate limiting, CORS and the startup checks.
/// The rules behind them are covered service-side by <see cref="OAuthServerTests"/>; these prove the
/// wire shape.
/// </summary>
public class OAuthEndpointTests
{
    // ---------- helpers ----------

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static async Task<JsonElement> RegisterAsync(OAuthTestHost host, string authMethod = "none")
    {
        var response = await host.Http.PostAsJsonAsync(OAuthPaths.Register, new Dictionary<string, object>
        {
            ["client_name"] = "Claude",
            ["redirect_uris"] = new[] { Callback },
            ["token_endpoint_auth_method"] = authMethod,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await JsonAsync(response);
    }

    private static string AuthorizeUrl(string clientId, string? redirectUri = Callback, string challenge = Challenge, string responseType = "code") =>
        $"{OAuthPaths.Authorize}?response_type={responseType}&client_id={clientId}"
        + (redirectUri == null ? "" : $"&redirect_uri={Uri.EscapeDataString(redirectUri)}")
        + $"&state=st%20ate&scope=mcp&code_challenge={challenge}&code_challenge_method=S256&resource={Uri.EscapeDataString(Resource)}";

    private static async Task<string> CodeAsync(OAuthTestHost host, string clientId)
    {
        var response = await host.Http.GetAsync(AuthorizeUrl(clientId));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var requestId = QueryValue(response.Headers.Location!.OriginalString, "request")!;
        var redirect = await host.ApproveAsAliceAsync(requestId, OrgAPublic);
        return QueryValue(redirect, "code")!;
    }

    private static Task<HttpResponseMessage> PostFormAsync(OAuthTestHost host, string path, Dictionary<string, string> form, string? basic = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(form) };
        if (basic != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        }
        return host.Http.SendAsync(request);
    }

    private static Dictionary<string, string> CodeForm(string clientId, string code) => new()
    {
        ["grant_type"] = "authorization_code",
        ["code"] = code,
        ["redirect_uri"] = Callback,
        ["code_verifier"] = Verifier,
        ["client_id"] = clientId,
        ["resource"] = Resource,
    };

    private static string Basic(string id, string secret) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Uri.EscapeDataString(id)}:{Uri.EscapeDataString(secret)}"));

    // ---------- discovery ----------

    [Fact]
    public async Task Authorization_server_metadata_names_every_endpoint_under_the_issuer()
    {
        await using var host = await StartAsync();
        var response = await host.Http.GetAsync(OAuthPaths.AuthorizationServerMetadata);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var doc = await JsonAsync(response);
        Assert.Equal(Issuer, doc.GetProperty("issuer").GetString());
        Assert.Equal(Issuer + "/oauth/authorize", doc.GetProperty("authorization_endpoint").GetString());
        Assert.Equal(Issuer + "/oauth/token", doc.GetProperty("token_endpoint").GetString());
        Assert.Equal(Issuer + "/oauth/register", doc.GetProperty("registration_endpoint").GetString());
        Assert.Equal(Issuer + "/oauth/revoke", doc.GetProperty("revocation_endpoint").GetString());
        Assert.Equal(["S256"], doc.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("none", doc.GetProperty("token_endpoint_auth_methods_supported").EnumerateArray().Select(e => e.GetString()));
        Assert.True(doc.GetProperty("authorization_response_iss_parameter_supported").GetBoolean());
    }

    [Theory]
    [InlineData("/.well-known/oauth-protected-resource/mcp")]
    [InlineData("/.well-known/oauth-protected-resource")]
    public async Task Protected_resource_metadata_points_at_this_issuer(string path)
    {
        await using var host = await StartAsync();
        var doc = await JsonAsync(await host.Http.GetAsync(path));
        Assert.Equal(Resource, doc.GetProperty("resource").GetString());
        Assert.Equal([Issuer], doc.GetProperty("authorization_servers").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task Nothing_is_mapped_while_OAuth_is_disabled()
    {
        await using var host = await StartAsync(oauth: false);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.GetAsync(OAuthPaths.AuthorizationServerMetadata)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.PostAsJsonAsync(OAuthPaths.Register, new { })).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://app.example.com")]
    [InlineData("https://app.example.com/threadiq")]
    [InlineData("not a url")]
    public async Task Startup_refuses_a_missing_or_unusable_issuer(string issuer)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            StartAsync(new Dictionary<string, string?> { ["Mcp:OAuth:Issuer"] = issuer }));
    }

    [Fact]
    public async Task A_localhost_issuer_may_use_http_and_a_trailing_slash_is_dropped()
    {
        await using var host = await StartAsync(new Dictionary<string, string?> { ["Mcp:OAuth:Issuer"] = "http://threadiq.dev.localhost:5211/" });
        var doc = await JsonAsync(await host.Http.GetAsync(OAuthPaths.AuthorizationServerMetadata));
        Assert.Equal("http://threadiq.dev.localhost:5211", doc.GetProperty("issuer").GetString());
    }

    // ---------- registration ----------

    [Fact]
    public async Task Register_returns_201_with_a_client_id_and_no_secret_for_a_public_client()
    {
        await using var host = await StartAsync();
        var doc = await RegisterAsync(host);
        Assert.False(string.IsNullOrEmpty(doc.GetProperty("client_id").GetString()));
        Assert.False(doc.TryGetProperty("client_secret", out _));
        Assert.Equal("none", doc.GetProperty("token_endpoint_auth_method").GetString());
        // No grant_types sent: the answer still says refresh tokens come with the code.
        Assert.Equal(["authorization_code", "refresh_token"], doc.GetProperty("grant_types").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task Register_refuses_a_non_https_redirect_with_invalid_redirect_uri()
    {
        await using var host = await StartAsync();
        var response = await host.Http.PostAsJsonAsync(OAuthPaths.Register, new Dictionary<string, object>
        {
            ["redirect_uris"] = new[] { "http://evil.example.com/cb" },
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_redirect_uri", (await JsonAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Register_refuses_a_body_that_is_not_json()
    {
        await using var host = await StartAsync();
        var response = await host.Http.PostAsync(OAuthPaths.Register, new StringContent("redirect_uris=x", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_client_metadata", (await JsonAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Register_is_rate_limited_per_address()
    {
        await using var host = await StartAsync(new Dictionary<string, string?> { ["Mcp:OAuth:RegistrationsPerHour"] = "2" });
        await RegisterAsync(host);
        await RegisterAsync(host);
        var response = await host.Http.PostAsJsonAsync(OAuthPaths.Register, new Dictionary<string, object> { ["redirect_uris"] = new[] { Callback } });
        Assert.Equal((HttpStatusCode)429, response.StatusCode);
        Assert.Equal("temporarily_unavailable", (await JsonAsync(response)).GetProperty("error").GetString());
    }

    // ---------- authorization ----------

    [Fact]
    public async Task Authorize_sends_the_browser_to_the_consent_page()
    {
        await using var host = await StartAsync();
        var client = await RegisterAsync(host);
        var response = await host.Http.GetAsync(AuthorizeUrl(client.GetProperty("client_id").GetString()!));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith("/oauth/consent?request=", location);
        await using var db = host.Db();
        Assert.True(await db.OAuthAuthorizationRequests.AnyAsync(r => r.PublicId == QueryValue(location, "request")));
    }

    [Fact]
    public async Task Authorize_with_an_unknown_client_shows_an_error_page_and_never_redirects()
    {
        await using var host = await StartAsync();
        var response = await host.Http.GetAsync(AuthorizeUrl("nope"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Authorize_with_an_unregistered_redirect_uri_shows_an_error_page()
    {
        await using var host = await StartAsync();
        var client = await RegisterAsync(host);
        var response = await host.Http.GetAsync(AuthorizeUrl(client.GetProperty("client_id").GetString()!, redirectUri: "https://evil.example.com/cb"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Authorize_errors_after_the_redirect_is_trusted_go_back_to_the_client_with_state_and_iss()
    {
        await using var host = await StartAsync();
        var client = await RegisterAsync(host);
        var response = await host.Http.GetAsync(AuthorizeUrl(client.GetProperty("client_id").GetString()!, responseType: "token"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith(Callback + "?", location);
        Assert.Equal("unsupported_response_type", QueryValue(location, "error"));
        Assert.Equal("st ate", QueryValue(location, "state"));
        Assert.Equal(Issuer, QueryValue(location, "iss"));
    }

    // ---------- token ----------

    [Fact]
    public async Task Token_exchanges_a_code_and_is_never_cached()
    {
        await using var host = await StartAsync();
        var clientId = (await RegisterAsync(host)).GetProperty("client_id").GetString()!;
        var code = await CodeAsync(host, clientId);

        var response = await PostFormAsync(host, OAuthPaths.Token, CodeForm(clientId, code));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());

        var doc = await JsonAsync(response);
        Assert.StartsWith("oat_", doc.GetProperty("access_token").GetString());
        Assert.StartsWith("ort_", doc.GetProperty("refresh_token").GetString());
        Assert.Equal("Bearer", doc.GetProperty("token_type").GetString());
        Assert.Equal(3600, doc.GetProperty("expires_in").GetInt32());
    }

    [Fact]
    public async Task Token_refuses_a_replayed_code_with_invalid_grant()
    {
        await using var host = await StartAsync();
        var clientId = (await RegisterAsync(host)).GetProperty("client_id").GetString()!;
        var code = await CodeAsync(host, clientId);
        Assert.Equal(HttpStatusCode.OK, (await PostFormAsync(host, OAuthPaths.Token, CodeForm(clientId, code))).StatusCode);

        var replay = await PostFormAsync(host, OAuthPaths.Token, CodeForm(clientId, code));
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal("invalid_grant", (await JsonAsync(replay)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Token_refuses_a_json_body()
    {
        await using var host = await StartAsync();
        var response = await host.Http.PostAsJsonAsync(OAuthPaths.Token, new { grant_type = "authorization_code" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_request", (await JsonAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Token_refuses_an_unsupported_grant_type()
    {
        await using var host = await StartAsync();
        var response = await PostFormAsync(host, OAuthPaths.Token, new() { ["grant_type"] = "password" });
        Assert.Equal("unsupported_grant_type", (await JsonAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task A_confidential_client_authenticates_with_basic_credentials()
    {
        await using var host = await StartAsync();
        var client = await RegisterAsync(host, "client_secret_basic");
        var clientId = client.GetProperty("client_id").GetString()!;
        var secret = client.GetProperty("client_secret").GetString()!;
        var code = await CodeAsync(host, clientId);

        var form = CodeForm(clientId, code);
        form.Remove("client_id");
        var response = await PostFormAsync(host, OAuthPaths.Token, form, Basic(clientId, secret));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_wrong_basic_secret_is_401_invalid_client_with_a_basic_challenge()
    {
        await using var host = await StartAsync();
        var client = await RegisterAsync(host, "client_secret_basic");
        var clientId = client.GetProperty("client_id").GetString()!;
        var code = await CodeAsync(host, clientId);

        var response = await PostFormAsync(host, OAuthPaths.Token, CodeForm(clientId, code), Basic(clientId, "wrong"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_client", (await JsonAsync(response)).GetProperty("error").GetString());
        Assert.StartsWith("Basic", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Credentials_in_both_the_header_and_the_form_are_refused()
    {
        await using var host = await StartAsync();
        var form = new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["refresh_token"] = "x", ["client_id"] = "a", ["client_secret"] = "b" };
        var response = await PostFormAsync(host, OAuthPaths.Token, form, Basic("a", "b"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_request", (await JsonAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Malformed_basic_credentials_are_invalid_client()
    {
        await using var host = await StartAsync();
        var response = await PostFormAsync(host, OAuthPaths.Token, new() { ["grant_type"] = "refresh_token" }, "%%%");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_client", (await JsonAsync(response)).GetProperty("error").GetString());
    }

    // ---------- revocation ----------

    [Fact]
    public async Task Revoke_answers_200_for_an_unknown_token_and_kills_a_refresh_token()
    {
        await using var host = await StartAsync();
        var clientId = (await RegisterAsync(host)).GetProperty("client_id").GetString()!;
        var code = await CodeAsync(host, clientId);
        var tokens = await JsonAsync(await PostFormAsync(host, OAuthPaths.Token, CodeForm(clientId, code)));
        var refresh = tokens.GetProperty("refresh_token").GetString()!;

        Assert.Equal(HttpStatusCode.OK, (await PostFormAsync(host, OAuthPaths.Revoke, new() { ["token"] = "ort_unknown", ["client_id"] = clientId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostFormAsync(host, OAuthPaths.Revoke, new() { ["token"] = refresh, ["client_id"] = clientId })).StatusCode);

        var after = await PostFormAsync(host, OAuthPaths.Token, new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["client_id"] = clientId });
        Assert.Equal("invalid_grant", (await JsonAsync(after)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Revoke_by_an_unknown_client_is_401()
    {
        await using var host = await StartAsync();
        var response = await PostFormAsync(host, OAuthPaths.Revoke, new() { ["token"] = "ort_x", ["client_id"] = "nobody" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- consent page ----------

    [Fact]
    public async Task The_consent_page_cannot_be_framed()
    {
        await using var host = await StartAsync();
        var response = await host.Http.GetAsync(OAuthPaths.ConsentPage + "?request=abc");
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
    }

    // ---------- CORS ----------

    [Fact]
    public async Task Browser_clients_on_any_origin_may_call_the_token_endpoint()
    {
        await using var host = await StartAsync();
        var preflight = new HttpRequestMessage(HttpMethod.Options, OAuthPaths.Token);
        preflight.Headers.Add("Origin", "http://localhost:6274");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type");
        var response = await host.Http.SendAsync(preflight);

        Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
        Assert.Equal("*", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }
}
