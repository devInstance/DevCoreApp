#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Api.Core.OAuth;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Moq;
using Xunit;
using static DevInstance.DevCoreApp.Server.Tests.Core.OAuth.OAuthTestHost;

namespace DevInstance.DevCoreApp.Server.Tests.Core.OAuth;

/// <summary>
/// The whole connector flow against the MCP endpoint (docs/mcp-oauth-plan.md §3, phase 3): discover
/// from the 401, register, authorize, approve for an organization, exchange the code, call a tool,
/// refresh, revoke, and be refused. Plus what OAuth must not change for personal access tokens.
/// </summary>
public class OAuthMcpEndToEndTests
{
    private const string MetadataUrl = Issuer + "/.well-known/oauth-protected-resource/mcp";

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static Task<HttpResponseMessage> PostFormAsync(OAuthTestHost host, string path, Dictionary<string, string> form) =>
        host.Http.PostAsync(path, new FormUrlEncodedContent(form));

    private static Task<HttpResponseMessage> PostMcpAsync(OAuthTestHost host, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } })
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return host.Http.SendAsync(request);
    }

    private static Task<McpClient> ConnectAsync(OAuthTestHost host, string token) =>
        McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(host.Http.BaseAddress!, "mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + token },
        }, host.Http, null, ownsHttpClient: false));

    private static async Task<JsonElement> ProbeAsync(McpClient client)
    {
        var result = await client.CallToolAsync("probe", new Dictionary<string, object?>());
        var text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));
        Assert.True(result.IsError != true, text);
        return JsonDocument.Parse(text).RootElement;
    }

    /// <summary>Register → authorize → approve for <paramref name="organization"/> → token. Returns the token response and client id.</summary>
    private static async Task<(JsonElement Tokens, string ClientId)> ConnectorSignInAsync(OAuthTestHost host, string organization)
    {
        var registration = await host.Http.PostAsJsonAsync(OAuthPaths.Register, new Dictionary<string, object>
        {
            ["client_name"] = "Claude",
            ["redirect_uris"] = new[] { Callback },
            ["token_endpoint_auth_method"] = "none",
        });
        var clientId = (await JsonAsync(registration)).GetProperty("client_id").GetString()!;

        var authorize = await host.Http.GetAsync(
            $"{OAuthPaths.Authorize}?response_type=code&client_id={clientId}&redirect_uri={Uri.EscapeDataString(Callback)}"
            + $"&state=s1&code_challenge={Challenge}&code_challenge_method=S256&resource={Uri.EscapeDataString(OAuthTestHost.Resource)}&scope=mcp");
        Assert.Equal(HttpStatusCode.Redirect, authorize.StatusCode);
        var requestId = QueryValue(authorize.Headers.Location!.OriginalString, "request")!;

        var redirect = await host.ApproveAsAliceAsync(requestId, organization);
        Assert.StartsWith(Callback, redirect);
        Assert.Equal("s1", QueryValue(redirect, "state"));

        var token = await PostFormAsync(host, OAuthPaths.Token, new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = QueryValue(redirect, "code")!,
            ["redirect_uri"] = Callback,
            ["code_verifier"] = Verifier,
            ["client_id"] = clientId,
            ["resource"] = OAuthTestHost.Resource,
        });
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        return (await JsonAsync(token), clientId);
    }

    [Fact]
    public async Task An_unauthenticated_call_points_the_client_at_the_resource_metadata()
    {
        await using var host = await StartAsync();
        var response = await PostMcpAsync(host, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var challenge = response.Headers.WwwAuthenticate.ToString();
        Assert.StartsWith("Bearer", challenge);
        Assert.Contains($"resource_metadata=\"{MetadataUrl}\"", challenge);
        Assert.DoesNotContain("invalid_token", challenge);
    }

    [Fact]
    public async Task The_full_connector_flow_works_and_ends_in_401_after_revocation()
    {
        await using var host = await StartAsync();
        var (tokens, clientId) = await ConnectorSignInAsync(host, OrgBPublic);
        var access = tokens.GetProperty("access_token").GetString()!;
        var refresh = tokens.GetProperty("refresh_token").GetString()!;

        // The tool runs as Alice, scoped to the organization she picked (B, not her primary A).
        await using (var client = await ConnectAsync(host, access))
        {
            var probe = await ProbeAsync(client);
            Assert.Equal(host.Alice.ApplicationUserId.ToString(), probe.GetProperty("userId").GetString());
            Assert.Equal("oauth", probe.GetProperty("method").GetString());
            Assert.Equal(OrgB.ToString(), probe.GetProperty("primary").GetString());
            Assert.Equal([OrgB.ToString()], probe.GetProperty("visible").EnumerateArray().Select(e => e.GetString()));
        }

        // Refresh rotates both tokens; the new access token works.
        var refreshed = await JsonAsync(await PostFormAsync(host, OAuthPaths.Token, new()
        {
            ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["client_id"] = clientId,
        }));
        var access2 = refreshed.GetProperty("access_token").GetString()!;
        var refresh2 = refreshed.GetProperty("refresh_token").GetString()!;
        Assert.NotEqual(access, access2);
        Assert.NotEqual(refresh, refresh2);
        Assert.Equal(HttpStatusCode.OK, (await PostMcpAsync(host, access2)).StatusCode);

        // Revoking the refresh token ends the grant: every access token of it stops working.
        Assert.Equal(HttpStatusCode.OK, (await PostFormAsync(host, OAuthPaths.Revoke, new() { ["token"] = refresh2, ["client_id"] = clientId })).StatusCode);
        var refused = await PostMcpAsync(host, access2);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        var challenge = refused.Headers.WwwAuthenticate.ToString();
        Assert.Contains("error=\"invalid_token\"", challenge);
        Assert.Contains($"resource_metadata=\"{MetadataUrl}\"", challenge);
    }

    [Fact]
    public async Task An_access_token_stops_working_when_the_owner_loses_the_organization()
    {
        await using var host = await StartAsync();
        var (tokens, _) = await ConnectorSignInAsync(host, OrgBPublic);
        var access = tokens.GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await PostMcpAsync(host, access)).StatusCode);

        await using (var db = host.Db())
        {
            db.UserOrganizations.RemoveRange(await db.UserOrganizations.Where(u => u.OrganizationId == OrgB).ToListAsync());
            await db.SaveChangesAsync();
        }
        // As the membership services do after a change: the resolver caches each user's organizations.
        using (var scope = host.App.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IOrganizationContextResolver>().InvalidateCache(host.Alice.ApplicationUserId);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostMcpAsync(host, access)).StatusCode);
    }

    [Fact]
    public async Task A_made_up_access_token_is_refused()
    {
        await using var host = await StartAsync();
        var response = await PostMcpAsync(host, "oat_" + new string('a', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("invalid_token", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task A_refresh_token_does_not_open_mcp()
    {
        await using var host = await StartAsync();
        var (tokens, _) = await ConnectorSignInAsync(host, OrgAPublic);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostMcpAsync(host, tokens.GetProperty("refresh_token").GetString())).StatusCode);
    }

    // ---------- connected apps ----------

    private static OAuthGrantService Grants(OAuthTestHost host, DevInstance.DevCoreApp.Server.Database.Core.Models.UserProfile profile, params Guid[] organizations)
    {
        var operation = new TestOperationContext { PrimaryOrganizationId = organizations[0], VisibleOrganizationIds = new HashSet<Guid>(organizations) };
        var auth = new Mock<IAuthorizationContext>();
        auth.Setup(a => a.CurrentProfile).Returns(profile);
        return new OAuthGrantService(new IScopeManagerMock(), host.Time, new TestRepositoryFactory(host.Options, operation), auth.Object, operation);
    }

    [Fact]
    public async Task Disconnecting_a_connected_app_ends_its_access_at_once()
    {
        await using var host = await StartAsync();
        var (tokens, _) = await ConnectorSignInAsync(host, OrgBPublic);
        var access = tokens.GetProperty("access_token").GetString()!;

        var mine = (await Grants(host, host.Alice, OrgA, OrgB).GetMyGrantsAsync(10, 0)).Result!;
        var grant = Assert.Single(mine.Items);
        Assert.Equal("Claude", grant.ClientName);
        Assert.Equal("B", grant.OrganizationName);
        Assert.Equal(OAuthGrantStatus.Active, grant.Status);

        var revoked = (await Grants(host, host.Alice, OrgA, OrgB).RevokeMyGrantAsync(grant.Id)).Result!;
        Assert.Equal(OAuthGrantStatus.Revoked, revoked.Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostMcpAsync(host, access)).StatusCode);
    }

    [Fact]
    public async Task Another_user_cannot_disconnect_someone_elses_app_but_an_admin_in_its_organization_can()
    {
        await using var host = await StartAsync();
        await ConnectorSignInAsync(host, OrgBPublic);
        var grantId = (await Grants(host, host.Alice, OrgA, OrgB).GetMyGrantsAsync(10, 0)).Result!.Items.Single().Id;

        var bob = new DevInstance.DevCoreApp.Server.Database.Core.Models.UserProfile
        {
            Id = Guid.NewGuid(), PublicId = "bob", ApplicationUserId = Guid.NewGuid(),
            FirstName = "Bob", LastName = "Test", Email = "bob@example.com", MiddleName = "", PhoneNumber = ""
        };
        await Assert.ThrowsAsync<DevInstance.WebServiceToolkit.Exceptions.RecordNotFoundException>(() =>
            Grants(host, bob, OrgB).RevokeMyGrantAsync(grantId));

        // The admin list is the organization filter: an admin of A alone does not see a grant in B.
        Assert.Empty((await Grants(host, bob, OrgA).GetGrantsAsync(10, 0)).Result!.Items);
        var inB = (await Grants(host, bob, OrgB).GetGrantsAsync(10, 0)).Result!.Items.Single();
        Assert.Equal("alice@example.com", inB.OwnerEmail);
        Assert.Equal(OAuthGrantStatus.Revoked, (await Grants(host, bob, OrgB).RevokeGrantAsync(grantId)).Result!.Status);
    }

    // ---------- personal access tokens with OAuth on ----------

    private static async Task<string> IssuePatAsync(OAuthTestHost host)
    {
        var operation = new TestOperationContext();
        operation.ScopeTo(OrgA);
        var auth = new Mock<IAuthorizationContext>();
        auth.Setup(a => a.CurrentProfile).Returns(host.Alice);
        var service = new PersonalAccessTokenService(new IScopeManagerMock(), host.Time,
            new TestRepositoryFactory(host.Options, operation), auth.Object, operation);
        return (await service.CreateMyTokenAsync(new PersonalAccessTokenCreateRequest { Name = "cli" })).Result!.PlainTextToken;
    }

    [Fact]
    public async Task Personal_access_tokens_keep_working_with_OAuth_enabled()
    {
        await using var host = await StartAsync();
        var pat = await IssuePatAsync(host);
        await using var client = await ConnectAsync(host, pat);
        var probe = await ProbeAsync(client);
        Assert.Equal("pat", probe.GetProperty("method").GetString());
        Assert.Equal(OrgA.ToString(), probe.GetProperty("primary").GetString());
    }

    [Fact]
    public async Task A_rejected_personal_access_token_also_gets_the_discovery_challenge()
    {
        await using var host = await StartAsync();
        var response = await PostMcpAsync(host, PersonalAccessTokenFormat.Marker + new string('b', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains($"resource_metadata=\"{MetadataUrl}\"", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Without_OAuth_the_challenge_is_a_plain_bearer_and_oauth_tokens_are_unknown()
    {
        await using var host = await StartAsync(oauth: false);
        var response = await PostMcpAsync(host, null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Browser_clients_may_call_the_mcp_endpoint_and_read_its_challenge()
    {
        await using var host = await StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { }) };
        request.Headers.Add("Origin", "http://localhost:6274");
        var response = await host.Http.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("*", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("WWW-Authenticate", response.Headers.GetValues("Access-Control-Expose-Headers").Single(), StringComparison.OrdinalIgnoreCase);
    }
}
