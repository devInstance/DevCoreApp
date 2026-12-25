#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.OAuth;

/// <summary>
/// The MCP authorization server (docs/mcp-oauth-plan.md) through the real repository over an
/// in-memory database: registration, the authorization request and consent, the code and refresh
/// grants with their replay rules, revocation, and the access-token validator.
/// </summary>
public class OAuthServerTests
{
    private const string Issuer = "https://app.example.com";
    private const string Resource = "https://app.example.com/mcp";
    private const string Callback = "https://claude.ai/api/mcp/auth_callback";

    // RFC 7636 appendix B.
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private static readonly Guid OrgA = Guid.NewGuid();
    private static readonly Guid OrgB = Guid.NewGuid();
    private static readonly Guid OrgC = Guid.NewGuid();
    private static readonly string OrgAPublic = IdGenerator.New();
    private static readonly string OrgBPublic = IdGenerator.New();
    private static readonly string OrgCPublic = IdGenerator.New();

    private sealed class TestClock : ITimeProvider
    {
        public DateTime CurrentTime { get; set; } = new(2020, 6, 7, 7, 0, 0, DateTimeKind.Utc);
        public int UtcTimeOffset => 0;
        public void Advance(TimeSpan by) => CurrentTime += by;
    }

    private sealed class World
    {
        public required TestRepositoryFactory Factory { get; init; }
        public required TestOperationContext Operation { get; init; }
        public required UserProfile Alice { get; init; }
        public TestClock Clock { get; } = new();
        public OAuthServerSettings Settings { get; } = new() { Enabled = true, Issuer = Issuer, Resource = Resource };

        /// <summary>The organizations Alice can currently see (drives the owner check).</summary>
        public HashSet<Guid> AliceOrganizations { get; set; } = new() { OrgA, OrgB };
        public bool AliceLockedOut { get; set; }

        private IOptions<OAuthServerSettings> Options => Microsoft.Extensions.Options.Options.Create(Settings);

        private static IAuthorizationContext Auth(UserProfile? profile)
        {
            var auth = new Mock<IAuthorizationContext>();
            auth.Setup(a => a.CurrentProfile).Returns(profile!);
            return auth.Object;
        }

        /// <summary>The protocol endpoints run before anyone is known: no organization is visible.</summary>
        public void Anonymous()
        {
            Operation.PrimaryOrganizationId = null;
            Operation.VisibleOrganizationIds = new HashSet<Guid>();
        }

        /// <summary>Alice signed in to the web app: primary A, sees what <see cref="AliceOrganizations"/> says.</summary>
        public void SignedInAsAlice()
        {
            Operation.PrimaryOrganizationId = OrgA;
            Operation.VisibleOrganizationIds = new HashSet<Guid>(AliceOrganizations);
        }

        public OAuthClientRegistrationService Registration()
        {
            Anonymous();
            return new(new IScopeManagerMock(), Clock, Factory, Auth(null), Options);
        }

        public OAuthAuthorizationService Authorization(UserProfile? profile) =>
            new(new IScopeManagerMock(), Clock, Factory, Auth(profile), Operation, Options);

        public OAuthTokenService Tokens()
        {
            Anonymous();
            return new(new IScopeManagerMock(), Clock, Factory, Auth(null), OwnerVerifier(), Options);
        }

        public OAuthAccessTokenValidator Validator()
        {
            Anonymous();
            return new(Factory, OwnerVerifier(), Clock, new IScopeManagerMock());
        }

        private ITokenOwnerVerifier OwnerVerifier()
        {
            var user = new ApplicationUser { Id = Alice.ApplicationUserId, Email = Alice.Email, UserName = Alice.Email };
            var users = new Mock<UserManager<ApplicationUser>>(Mock.Of<IUserStore<ApplicationUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);
            users.Setup(u => u.FindByIdAsync(Alice.ApplicationUserId.ToString())).ReturnsAsync(user);
            users.Setup(u => u.IsLockedOutAsync(user)).ReturnsAsync(() => AliceLockedOut);
            users.Setup(u => u.GetRolesAsync(user)).ReturnsAsync(new List<string> { "User" });

            var organizations = new Mock<IOrganizationContextResolver>();
            organizations.Setup(o => o.ResolveAsync(Alice.ApplicationUserId)).ReturnsAsync(() => new OrganizationContextResult
            {
                PrimaryOrganizationId = OrgA,
                VisibleOrganizationIds = new HashSet<Guid>(AliceOrganizations)
            });
            return new TokenOwnerVerifier(users.Object, organizations.Object);
        }

        public async Task<T> ReadAsync<T>(Func<TestDbContext, Task<T>> read)
        {
            await using var db = Factory.CreateContext();
            return await read(db);
        }
    }

    private static async Task<World> CreateWorldAsync()
    {
        var operation = new TestOperationContext();
        var factory = new TestRepositoryFactory(TestRepositoryFactory.NewDatabase(), operation);
        var alice = new UserProfile
        {
            Id = Guid.NewGuid(), PublicId = IdGenerator.New(), ApplicationUserId = Guid.NewGuid(),
            FirstName = "Alice", LastName = "Test", Email = "alice@example.com", MiddleName = "", PhoneNumber = ""
        };

        await using (var db = factory.CreateContext())
        {
            db.Organizations.AddRange(
                new Organization { Id = OrgA, PublicId = OrgAPublic, Name = "A", Code = "A", Path = "/a", Type = "Root" },
                new Organization { Id = OrgB, PublicId = OrgBPublic, Name = "B", Code = "B", Path = "/b", Type = "Root" },
                new Organization { Id = OrgC, PublicId = OrgCPublic, Name = "C", Code = "C", Path = "/c", Type = "Root" });
            db.UserProfiles.Add(alice);
            await db.SaveChangesAsync();
        }

        return new World { Factory = factory, Operation = operation, Alice = alice };
    }

    private static Task<OAuthClientRegistrationResponse> RegisterAsync(World world, string authMethod = OAuthClientAuthMethods.None) =>
        world.Registration().RegisterAsync(new OAuthClientRegistrationRequest
        {
            ClientName = "Claude",
            RedirectUris = [Callback],
            TokenEndpointAuthMethod = authMethod,
            GrantTypes = [OAuthGrantTypes.AuthorizationCode, OAuthGrantTypes.RefreshToken]
        });

    private static OAuthAuthorizeRequest AuthorizeRequest(string clientId) => new()
    {
        ResponseType = "code",
        ClientId = clientId,
        RedirectUri = Callback,
        State = "xyz",
        Scope = "mcp",
        CodeChallenge = Challenge,
        CodeChallengeMethod = "S256",
        Resource = Resource
    };

    private static async Task<string> BeginAsync(World world, string clientId)
    {
        world.Anonymous();
        return await world.Authorization(null).BeginAsync(AuthorizeRequest(clientId));
    }

    /// <summary>Registers, starts, approves for the organization; returns the client and the code.</summary>
    private static async Task<(OAuthClientRegistrationResponse Client, string Code)> ApprovedCodeAsync(
        World world, string orgPublicId, string authMethod = OAuthClientAuthMethods.None)
    {
        var client = await RegisterAsync(world, authMethod);
        var requestId = await BeginAsync(world, client.ClientId);
        world.SignedInAsAlice();
        var result = await world.Authorization(world.Alice).ApproveAsync(requestId, new OAuthConsentApproval { OrganizationId = orgPublicId });
        return (client, QueryValue(result.Result!.RedirectUrl, "code")!);
    }

    private static Task<OAuthTokenResponse> ExchangeAsync(World world, OAuthClientRegistrationResponse client, string code, string verifier = Verifier) =>
        world.Tokens().ExchangeAsync(new OAuthTokenRequest
        {
            GrantType = OAuthGrantTypes.AuthorizationCode,
            Code = code,
            CodeVerifier = verifier,
            RedirectUri = Callback,
            ClientId = client.ClientId,
            ClientSecret = client.ClientSecret,
            Resource = Resource
        });

    private static Task<OAuthTokenResponse> RefreshAsync(World world, OAuthClientRegistrationResponse client, string refreshToken) =>
        world.Tokens().ExchangeAsync(new OAuthTokenRequest
        {
            GrantType = OAuthGrantTypes.RefreshToken,
            RefreshToken = refreshToken,
            ClientId = client.ClientId,
            ClientSecret = client.ClientSecret
        });

    private static async Task<(OAuthClientRegistrationResponse Client, OAuthTokenResponse Tokens)> ConnectedAsync(World world, string orgPublicId)
    {
        var (client, code) = await ApprovedCodeAsync(world, orgPublicId);
        return (client, await ExchangeAsync(world, client, code));
    }

    private static string? QueryValue(string url, string name) =>
        new Uri(url).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .Where(p => p[0] == name)
            .Select(p => Uri.UnescapeDataString(p[1]))
            .FirstOrDefault();

    private static Task<OAuthGrant> SingleGrantAsync(World world) =>
        world.ReadAsync(db => db.OAuthGrants.IgnoreQueryFilters().SingleAsync());

    // ---------- Pure rules ----------

    [Theory]
    [InlineData("https://claude.ai/api/mcp/auth_callback", true)]
    [InlineData("http://localhost:33418/callback", true)]
    [InlineData("http://127.0.0.1:6274/oauth/callback", true)]
    [InlineData("http://claude.ai/callback", false)]
    [InlineData("https://claude.ai/callback#frag", false)]
    [InlineData("myapp://callback", false)]
    [InlineData("/relative", false)]
    public void redirect_uris_must_be_https_or_loopback_http(string uri, bool accepted)
    {
        Assert.Equal(accepted, OAuthRedirectUris.IsAcceptable(uri, Array.Empty<string>(), out _));
    }

    [Fact]
    public void the_redirect_allow_list_limits_hosts_but_never_loopback()
    {
        var allowed = new[] { "claude.ai" };
        Assert.True(OAuthRedirectUris.IsAcceptable("https://CLAUDE.ai/cb", allowed, out _));
        Assert.False(OAuthRedirectUris.IsAcceptable("https://evil.example/cb", allowed, out _));
        Assert.True(OAuthRedirectUris.IsAcceptable("http://localhost:9000/cb", allowed, out _));
    }

    [Fact]
    public void append_query_keeps_an_existing_query_and_escapes_values()
    {
        var url = OAuthRedirectUris.AppendQuery("https://c.example/cb?x=1", ("code", "a b"), ("state", null), ("iss", Issuer));
        Assert.Equal("https://c.example/cb?x=1&code=a%20b&iss=https%3A%2F%2Fapp.example.com", url);
    }

    [Fact]
    public void pkce_s256_matches_the_rfc_7636_example()
    {
        Assert.Equal(Challenge, Pkce.ComputeChallenge(Verifier));
        Assert.True(Pkce.Verify(Verifier, Challenge));
        Assert.False(Pkce.Verify(Verifier[..^1] + "Y", Challenge));
        Assert.False(Pkce.Verify("short", Challenge));
        Assert.True(Pkce.IsValidChallenge(Challenge));
        Assert.False(Pkce.IsValidChallenge(Challenge + "A"));
        Assert.False(Pkce.IsValidChallenge(Challenge[..^1] + "="));
    }

    // ---------- Registration ----------

    [Fact]
    public async Task a_public_client_registers_without_a_secret()
    {
        var world = await CreateWorldAsync();

        var response = await RegisterAsync(world, OAuthClientAuthMethods.None);

        Assert.Null(response.ClientSecret);
        Assert.Equal(new[] { Callback }, response.RedirectUris);
        var stored = await world.ReadAsync(db => db.OAuthClients.SingleAsync());
        Assert.Equal(response.ClientId, stored.ClientId);
        Assert.Null(stored.ClientSecretHash);
        Assert.Equal("Claude", stored.ClientName);
        Assert.Equal(new[] { Callback }, stored.RedirectUris);
    }

    [Fact]
    public async Task an_omitted_auth_method_means_client_secret_basic_and_returns_a_secret_once()
    {
        var world = await CreateWorldAsync();

        var response = await world.Registration().RegisterAsync(new OAuthClientRegistrationRequest { RedirectUris = [Callback] });

        Assert.Equal(OAuthClientAuthMethods.ClientSecretBasic, response.TokenEndpointAuthMethod);
        Assert.StartsWith(OAuthTokenFormat.ClientSecretMarker, response.ClientSecret);
        Assert.Equal(0, response.ClientSecretExpiresAt);
        Assert.Equal(OAuthClientRegistrationService.DefaultClientName, response.ClientName);
        var stored = await world.ReadAsync(db => db.OAuthClients.SingleAsync());
        Assert.Equal(OAuthTokenFormat.Hash(response.ClientSecret!), stored.ClientSecretHash);
    }

    [Fact]
    public async Task registration_refuses_bad_redirects_and_unsupported_grants()
    {
        var world = await CreateWorldAsync();
        var service = world.Registration();

        var noRedirect = await Assert.ThrowsAsync<OAuthException>(() => service.RegisterAsync(new OAuthClientRegistrationRequest()));
        Assert.Equal(OAuthErrors.InvalidRedirectUri, noRedirect.Error);

        var httpRedirect = await Assert.ThrowsAsync<OAuthException>(() =>
            service.RegisterAsync(new OAuthClientRegistrationRequest { RedirectUris = ["http://evil.example/cb"] }));
        Assert.Equal(OAuthErrors.InvalidRedirectUri, httpRedirect.Error);

        var implicitGrant = await Assert.ThrowsAsync<OAuthException>(() =>
            service.RegisterAsync(new OAuthClientRegistrationRequest { RedirectUris = [Callback], GrantTypes = ["implicit"] }));
        Assert.Equal(OAuthErrors.InvalidClientMetadata, implicitGrant.Error);

        world.Settings.AllowedRedirectHosts = ["example.org"];
        var notAllowed = await Assert.ThrowsAsync<OAuthException>(() =>
            world.Registration().RegisterAsync(new OAuthClientRegistrationRequest { RedirectUris = [Callback] }));
        Assert.Equal(OAuthErrors.InvalidRedirectUri, notAllowed.Error);
    }

    // ---------- Authorization request ----------

    [Fact]
    public async Task errors_before_the_redirect_uri_is_trusted_are_never_redirected()
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        world.Anonymous();
        var service = world.Authorization(null);

        var unknown = await Assert.ThrowsAsync<OAuthException>(() => service.BeginAsync(AuthorizeRequest("nope")));
        Assert.Null(unknown.RedirectUri);

        var request = AuthorizeRequest(client.ClientId);
        request.RedirectUri = "https://evil.example/cb";
        var mismatch = await Assert.ThrowsAsync<OAuthException>(() => service.BeginAsync(request));
        Assert.Null(mismatch.RedirectUri);
    }

    [Theory]
    [InlineData(null, "S256")]       // no challenge
    [InlineData(Challenge, "plain")] // plain PKCE
    [InlineData(Challenge, null)]    // method omitted = plain
    public async Task pkce_s256_is_required(string? challenge, string? method)
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        world.Anonymous();
        var request = AuthorizeRequest(client.ClientId);
        request.CodeChallenge = challenge;
        request.CodeChallengeMethod = method;

        var ex = await Assert.ThrowsAsync<OAuthException>(() => world.Authorization(null).BeginAsync(request));

        Assert.Equal(OAuthErrors.InvalidRequest, ex.Error);
        Assert.Equal(Callback, ex.RedirectUri);
        Assert.Equal("xyz", ex.State);
    }

    [Fact]
    public async Task a_resource_other_than_the_mcp_endpoint_is_an_invalid_target()
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        world.Anonymous();
        var request = AuthorizeRequest(client.ClientId);
        request.Resource = "https://other.example/mcp";

        var ex = await Assert.ThrowsAsync<OAuthException>(() => world.Authorization(null).BeginAsync(request));

        Assert.Equal(OAuthErrors.InvalidTarget, ex.Error);
        Assert.Equal(Callback, ex.RedirectUri);
    }

    [Fact]
    public async Task the_only_registered_redirect_uri_may_be_omitted()
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        world.Anonymous();
        var request = AuthorizeRequest(client.ClientId);
        request.RedirectUri = null;

        var id = await world.Authorization(null).BeginAsync(request);

        var stored = await world.ReadAsync(db => db.OAuthAuthorizationRequests.SingleAsync(r => r.PublicId == id));
        Assert.Equal(Callback, stored.RedirectUri);
        Assert.Equal(OAuthScopes.Mcp, stored.Scope);
        Assert.Equal(world.Clock.CurrentTime + world.Settings.AuthorizationRequestLifetime, stored.ExpiresAt);
    }

    // ---------- Consent ----------

    [Fact]
    public async Task consent_shows_the_client_the_redirect_host_and_the_users_organizations()
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        var id = await BeginAsync(world, client.ClientId);
        world.SignedInAsAlice();

        var consent = (await world.Authorization(world.Alice).GetConsentAsync(id)).Result!;

        Assert.Equal("Claude", consent.ClientName);
        Assert.Equal("claude.ai", consent.RedirectHost);
        Assert.Equal(new[] { "A", "B" }, consent.Organizations.Select(o => o.Name));
        Assert.True(consent.Organizations.Single(o => o.Name == "A").IsPrimary);
        Assert.False(consent.Organizations.Single(o => o.Name == "B").IsPrimary);
    }

    [Fact]
    public async Task approving_binds_the_chosen_organization_and_returns_code_state_and_issuer()
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        var id = await BeginAsync(world, client.ClientId);
        world.SignedInAsAlice();

        var result = (await world.Authorization(world.Alice).ApproveAsync(id, new OAuthConsentApproval { OrganizationId = OrgBPublic })).Result!;

        Assert.StartsWith(Callback + "?", result.RedirectUrl);
        Assert.Equal("xyz", QueryValue(result.RedirectUrl, "state"));
        Assert.Equal(Issuer, QueryValue(result.RedirectUrl, "iss"));
        var code = QueryValue(result.RedirectUrl, "code")!;
        var stored = await world.ReadAsync(db => db.OAuthAuthorizationRequests.SingleAsync(r => r.PublicId == id));
        Assert.Equal(OrgB, stored.OrganizationId);
        Assert.Equal(world.Alice.Id, stored.UserProfileId);
        Assert.Equal(OAuthTokenFormat.Hash(code), stored.CodeHash);
    }

    [Fact]
    public async Task an_organization_the_user_cannot_see_is_refused()
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        var id = await BeginAsync(world, client.ClientId);
        world.SignedInAsAlice();

        await Assert.ThrowsAsync<BadRequestException>(() =>
            world.Authorization(world.Alice).ApproveAsync(id, new OAuthConsentApproval { OrganizationId = OrgCPublic }));
    }

    [Fact]
    public async Task a_request_is_answered_once_and_expires()
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        var answered = await BeginAsync(world, client.ClientId);
        var stale = await BeginAsync(world, client.ClientId);
        world.SignedInAsAlice();
        var service = world.Authorization(world.Alice);

        await service.ApproveAsync(answered, new OAuthConsentApproval { OrganizationId = OrgAPublic });
        await Assert.ThrowsAsync<RecordConflictException>(() =>
            service.ApproveAsync(answered, new OAuthConsentApproval { OrganizationId = OrgAPublic }));

        world.Clock.Advance(world.Settings.AuthorizationRequestLifetime + TimeSpan.FromSeconds(1));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.GetConsentAsync(stale));

        await Assert.ThrowsAsync<RecordNotFoundException>(() => service.GetConsentAsync("missing"));
    }

    [Fact]
    public async Task denying_redirects_with_access_denied()
    {
        var world = await CreateWorldAsync();
        var client = await RegisterAsync(world);
        var id = await BeginAsync(world, client.ClientId);
        world.SignedInAsAlice();

        var result = (await world.Authorization(world.Alice).DenyAsync(id)).Result!;

        Assert.Equal(OAuthErrors.AccessDenied, QueryValue(result.RedirectUrl, "error"));
        Assert.Equal("xyz", QueryValue(result.RedirectUrl, "state"));
        Assert.Null(QueryValue(result.RedirectUrl, "code"));
    }

    // ---------- authorization_code ----------

    [Fact]
    public async Task a_code_is_exchanged_for_a_token_pair_bound_to_the_chosen_organization()
    {
        var world = await CreateWorldAsync();
        var (client, code) = await ApprovedCodeAsync(world, OrgBPublic);

        var tokens = await ExchangeAsync(world, client, code);

        Assert.True(OAuthTokenFormat.LooksLikeAccessToken(tokens.AccessToken));
        Assert.True(OAuthTokenFormat.LooksLikeRefreshToken(tokens.RefreshToken));
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.Equal(3600, tokens.ExpiresIn);
        Assert.Equal(OAuthScopes.Mcp, tokens.Scope);

        var grant = await SingleGrantAsync(world);
        Assert.Equal(OrgB, grant.OrganizationId);
        Assert.Equal(world.Alice.Id, grant.UserProfileId);
        var rows = await world.ReadAsync(db => db.OAuthTokens.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(2, rows.Count);
        Assert.All(rows, t => Assert.Equal(OrgB, t.OrganizationId));
        Assert.Contains(rows, t => t.Kind == OAuthTokenKind.Access && t.TokenHash == OAuthTokenFormat.Hash(tokens.AccessToken));
        Assert.Contains(rows, t => t.Kind == OAuthTokenKind.Refresh && t.TokenHash == OAuthTokenFormat.Hash(tokens.RefreshToken));
    }

    [Fact]
    public async Task a_wrong_code_verifier_is_an_invalid_grant()
    {
        var world = await CreateWorldAsync();
        var (client, code) = await ApprovedCodeAsync(world, OrgAPublic);

        var ex = await Assert.ThrowsAsync<OAuthException>(() => ExchangeAsync(world, client, code, verifier: new string('a', 43)));

        Assert.Equal(OAuthErrors.InvalidGrant, ex.Error);
    }

    [Fact]
    public async Task a_replayed_code_is_refused_and_revokes_the_grant_it_produced()
    {
        var world = await CreateWorldAsync();
        var (client, code) = await ApprovedCodeAsync(world, OrgAPublic);
        await ExchangeAsync(world, client, code);

        var ex = await Assert.ThrowsAsync<OAuthException>(() => ExchangeAsync(world, client, code));

        Assert.Equal(OAuthErrors.InvalidGrant, ex.Error);
        Assert.NotNull((await SingleGrantAsync(world)).RevokedAt);
    }

    [Fact]
    public async Task an_expired_code_is_refused()
    {
        var world = await CreateWorldAsync();
        var (client, code) = await ApprovedCodeAsync(world, OrgAPublic);
        world.Clock.Advance(world.Settings.CodeLifetime + TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<OAuthException>(() => ExchangeAsync(world, client, code));

        Assert.Equal(OAuthErrors.InvalidGrant, ex.Error);
    }

    [Fact]
    public async Task a_code_issued_to_another_client_is_refused()
    {
        var world = await CreateWorldAsync();
        var (_, code) = await ApprovedCodeAsync(world, OrgAPublic);
        var other = await RegisterAsync(world);

        var ex = await Assert.ThrowsAsync<OAuthException>(() => ExchangeAsync(world, other, code));

        Assert.Equal(OAuthErrors.InvalidGrant, ex.Error);
    }

    [Fact]
    public async Task a_confidential_client_must_present_its_secret()
    {
        var world = await CreateWorldAsync();
        var (client, code) = await ApprovedCodeAsync(world, OrgAPublic, OAuthClientAuthMethods.ClientSecretPost);
        var wrongSecret = new OAuthClientRegistrationResponse { ClientId = client.ClientId, ClientSecret = "ocs_wrong" };

        var ex = await Assert.ThrowsAsync<OAuthException>(() => ExchangeAsync(world, wrongSecret, code));
        Assert.Equal(OAuthErrors.InvalidClient, ex.Error);
        Assert.Equal(401, ex.StatusCode);

        var tokens = await ExchangeAsync(world, client, code);
        Assert.NotEmpty(tokens.AccessToken);
    }

    [Fact]
    public async Task an_unknown_grant_type_is_unsupported()
    {
        var world = await CreateWorldAsync();

        var ex = await Assert.ThrowsAsync<OAuthException>(() =>
            world.Tokens().ExchangeAsync(new OAuthTokenRequest { GrantType = "password", ClientId = "x" }));

        Assert.Equal(OAuthErrors.UnsupportedGrantType, ex.Error);
    }

    // ---------- refresh_token ----------

    [Fact]
    public async Task a_refresh_rotates_the_pair_and_spends_the_old_refresh_token()
    {
        var world = await CreateWorldAsync();
        var (client, first) = await ConnectedAsync(world, OrgAPublic);
        world.Clock.Advance(TimeSpan.FromMinutes(30));

        var second = await RefreshAsync(world, client, first.RefreshToken);

        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        var oldHash = OAuthTokenFormat.Hash(first.RefreshToken);
        var newHash = OAuthTokenFormat.Hash(second.RefreshToken);
        var old = await world.ReadAsync(db => db.OAuthTokens.IgnoreQueryFilters().SingleAsync(t => t.TokenHash == oldHash));
        var successor = await world.ReadAsync(db => db.OAuthTokens.IgnoreQueryFilters().SingleAsync(t => t.TokenHash == newHash));
        Assert.Equal(world.Clock.CurrentTime, old.ConsumedAt);
        Assert.Equal(successor.Id, old.ReplacedById);
        Assert.Equal(world.Clock.CurrentTime + world.Settings.RefreshTokenLifetime, successor.ExpiresAt);
    }

    [Fact]
    public async Task a_spent_refresh_token_within_the_grace_is_refused_without_revoking()
    {
        var world = await CreateWorldAsync();
        var (client, first) = await ConnectedAsync(world, OrgAPublic);
        await RefreshAsync(world, client, first.RefreshToken);
        world.Clock.Advance(TimeSpan.FromSeconds(10));

        var ex = await Assert.ThrowsAsync<OAuthException>(() => RefreshAsync(world, client, first.RefreshToken));

        Assert.Equal(OAuthErrors.InvalidGrant, ex.Error);
        Assert.Null((await SingleGrantAsync(world)).RevokedAt);
    }

    [Fact]
    public async Task a_spent_refresh_token_after_the_grace_revokes_the_grant()
    {
        var world = await CreateWorldAsync();
        var (client, first) = await ConnectedAsync(world, OrgAPublic);
        var second = await RefreshAsync(world, client, first.RefreshToken);
        world.Clock.Advance(OAuthTokenService.RefreshRotationGrace + TimeSpan.FromSeconds(1));

        await Assert.ThrowsAsync<OAuthException>(() => RefreshAsync(world, client, first.RefreshToken));

        Assert.NotNull((await SingleGrantAsync(world)).RevokedAt);
        var ex = await Assert.ThrowsAsync<OAuthException>(() => RefreshAsync(world, client, second.RefreshToken));
        Assert.Equal(OAuthErrors.InvalidGrant, ex.Error);
    }

    [Fact]
    public async Task a_refresh_is_refused_once_the_owner_loses_the_organization()
    {
        var world = await CreateWorldAsync();
        var (client, first) = await ConnectedAsync(world, OrgBPublic);
        world.AliceOrganizations = new() { OrgA };

        var ex = await Assert.ThrowsAsync<OAuthException>(() => RefreshAsync(world, client, first.RefreshToken));

        Assert.Equal(OAuthErrors.InvalidGrant, ex.Error);
    }

    [Fact]
    public async Task an_access_token_cannot_be_used_as_a_refresh_token()
    {
        var world = await CreateWorldAsync();
        var (client, first) = await ConnectedAsync(world, OrgAPublic);

        var ex = await Assert.ThrowsAsync<OAuthException>(() => RefreshAsync(world, client, first.AccessToken));

        Assert.Equal(OAuthErrors.InvalidGrant, ex.Error);
    }

    // ---------- Revocation ----------

    [Fact]
    public async Task revoking_a_refresh_token_revokes_the_grant()
    {
        var world = await CreateWorldAsync();
        var (client, tokens) = await ConnectedAsync(world, OrgAPublic);

        await world.Tokens().RevokeAsync(tokens.RefreshToken, client.ClientId, client.ClientSecret);

        Assert.NotNull((await SingleGrantAsync(world)).RevokedAt);
        Assert.False((await world.Validator().ValidateAsync(tokens.AccessToken)).Succeeded);
    }

    [Fact]
    public async Task revoking_an_access_token_ends_only_that_token()
    {
        var world = await CreateWorldAsync();
        var (client, tokens) = await ConnectedAsync(world, OrgAPublic);

        await world.Tokens().RevokeAsync(tokens.AccessToken, client.ClientId, client.ClientSecret);

        Assert.False((await world.Validator().ValidateAsync(tokens.AccessToken)).Succeeded);
        Assert.Null((await SingleGrantAsync(world)).RevokedAt);
        Assert.NotEmpty((await RefreshAsync(world, client, tokens.RefreshToken)).AccessToken);
    }

    [Fact]
    public async Task revoking_an_unknown_or_foreign_token_is_silently_ignored()
    {
        var world = await CreateWorldAsync();
        var (_, tokens) = await ConnectedAsync(world, OrgAPublic);
        var other = await RegisterAsync(world);

        await world.Tokens().RevokeAsync("ort_unknown", other.ClientId, null);
        await world.Tokens().RevokeAsync(tokens.RefreshToken, other.ClientId, null);

        Assert.Null((await SingleGrantAsync(world)).RevokedAt);
    }

    // ---------- Access-token validator ----------

    [Fact]
    public async Task a_valid_access_token_authenticates_as_the_owner_in_the_grants_organization()
    {
        var world = await CreateWorldAsync();
        var (_, tokens) = await ConnectedAsync(world, OrgBPublic);

        var result = await world.Validator().ValidateAsync(tokens.AccessToken);

        Assert.True(result.Succeeded, result.FailureReason);
        Assert.Equal(world.Alice.ApplicationUserId, result.Identity!.ApplicationUserId);
        Assert.Equal(OrgB, result.Identity.OrganizationId);
        Assert.Equal("Claude", result.Identity.ClientName);
        Assert.Equal(new[] { "User" }, result.Identity.Roles);
        Assert.Equal((await SingleGrantAsync(world)).PublicId, result.Identity.GrantId);
    }

    [Fact]
    public async Task an_expired_access_token_is_refused()
    {
        var world = await CreateWorldAsync();
        var (_, tokens) = await ConnectedAsync(world, OrgAPublic);
        world.Clock.Advance(world.Settings.AccessTokenLifetime);

        var result = await world.Validator().ValidateAsync(tokens.AccessToken);

        Assert.False(result.Succeeded);
        Assert.Contains("expired", result.FailureReason);
    }

    [Fact]
    public async Task an_access_token_is_refused_when_the_owner_leaves_the_organization_or_is_locked_out()
    {
        var world = await CreateWorldAsync();
        var (_, tokens) = await ConnectedAsync(world, OrgBPublic);

        world.AliceOrganizations = new() { OrgA };
        Assert.False((await world.Validator().ValidateAsync(tokens.AccessToken)).Succeeded);

        world.AliceOrganizations = new() { OrgA, OrgB };
        world.AliceLockedOut = true;
        Assert.False((await world.Validator().ValidateAsync(tokens.AccessToken)).Succeeded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("pat_0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData("oat_short")]
    public async Task malformed_or_foreign_tokens_are_refused(string token)
    {
        var world = await CreateWorldAsync();

        Assert.False((await world.Validator().ValidateAsync(token)).Succeeded);
    }

    [Fact]
    public async Task a_refresh_token_is_not_an_access_token()
    {
        var world = await CreateWorldAsync();
        var (_, tokens) = await ConnectedAsync(world, OrgAPublic);

        Assert.False((await world.Validator().ValidateAsync(tokens.RefreshToken)).Succeeded);
    }
}
