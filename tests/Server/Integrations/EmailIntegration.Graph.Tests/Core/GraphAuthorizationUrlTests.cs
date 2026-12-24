// Copyright (c) DevInstance LLC. All rights reserved.

using System.Web;
using Xunit;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;
using DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Tests.Core;

/// <summary>
/// The consent URL. Every parameter here is compared by Entra against the app registration, and a
/// wrong one fails on the way back rather than at the point of the mistake — so the shape is worth
/// pinning down.
/// </summary>
public class GraphAuthorizationUrlTests
{
    private const string RedirectUri = "https://crm.test/api/integrations/email/callback";

    /// <summary>Building the URL touches no transport; the factory only satisfies the constructor.</summary>
    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private static GraphTokenClient Client()
    {
        var settings = GraphMailSettings.TryCreate(new MailProviderOptions
        {
            Key = "microsoft",
            Type = "MicrosoftGraph",
            ClientId = "client",
            ClientSecret = "secret",
            TenantId = "contoso",
            Scopes = { "offline_access", "https://graph.microsoft.com/Mail.Read" }
        }, out var error);

        Assert.Null(error);
        return new GraphTokenClient(settings!, new StubHttpClientFactory());
    }

    private static System.Collections.Specialized.NameValueCollection Query(Uri uri)
        => HttpUtility.ParseQueryString(uri.Query);

    [Fact]
    public void the_authorization_request_asks_for_a_code_not_a_token()
    {
        // Implicit and hybrid flows are deliberately unused: tokens must never reach the browser,
        // which is what lets this stay a confidential client.
        var url = Client().BuildAuthorizationUrl(new MailAuthorizationRequest
        {
            RedirectUri = RedirectUri,
            State = "state"
        });

        var query = Query(url);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("query", query["response_mode"]);
        Assert.Equal(RedirectUri, query["redirect_uri"]);
        Assert.Equal("client", query["client_id"]);
    }

    [Fact]
    public void a_pkce_challenge_is_sent_as_s256_when_one_is_supplied()
    {
        // Entra rejects the authorization request outright with AADSTS9002325 when it classes the
        // client as public or cross-origin — which it does for .localhost development hosts — so
        // this is what makes the flow work off a developer machine.
        var url = Client().BuildAuthorizationUrl(new MailAuthorizationRequest
        {
            RedirectUri = RedirectUri,
            State = "state",
            CodeChallenge = "abc123"
        });

        var query = Query(url);
        Assert.Equal("abc123", query["code_challenge"]);
        Assert.Equal("S256", query["code_challenge_method"]);
    }

    [Fact]
    public void pkce_parameters_are_omitted_entirely_when_no_challenge_is_supplied()
    {
        // A half-formed PKCE request — method without challenge — is worse than none at all.
        var url = Client().BuildAuthorizationUrl(new MailAuthorizationRequest
        {
            RedirectUri = RedirectUri,
            State = "state"
        });

        var query = Query(url);
        Assert.Null(query["code_challenge"]);
        Assert.Null(query["code_challenge_method"]);
    }

    [Fact]
    public void the_login_hint_is_included_only_when_given()
    {
        var withHint = Client().BuildAuthorizationUrl(new MailAuthorizationRequest
        {
            RedirectUri = RedirectUri,
            State = "state",
            LoginHint = "rep@example.test"
        });

        var without = Client().BuildAuthorizationUrl(new MailAuthorizationRequest
        {
            RedirectUri = RedirectUri,
            State = "state"
        });

        Assert.Equal("rep@example.test", Query(withHint)["login_hint"]);
        Assert.Null(Query(without)["login_hint"]);
    }

    [Fact]
    public void the_account_chooser_is_always_forced()
    {
        // Without it a browser already signed into a personal account connects the wrong mailbox
        // silently.
        var url = Client().BuildAuthorizationUrl(new MailAuthorizationRequest
        {
            RedirectUri = RedirectUri,
            State = "state"
        });

        Assert.Equal("select_account", Query(url)["prompt"]);
    }
}
