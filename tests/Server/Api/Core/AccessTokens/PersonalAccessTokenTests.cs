#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.AccessTokens;

/// <summary>
/// Personal access tokens through the real repository over an in-memory database: issuing (hash
/// stored, plaintext returned once), owner vs. administrator scoping, and every reason the
/// validator refuses a token.
/// </summary>
public class PersonalAccessTokenTests
{
    private static readonly Guid OrgA = Guid.NewGuid();
    private static readonly Guid OrgB = Guid.NewGuid();

    private sealed class World
    {
        public required TestRepositoryFactory Factory { get; init; }
        public required TestOperationContext Operation { get; init; }
        public required UserProfile Alice { get; init; }   // org A
        public required UserProfile Bob { get; init; }     // org A
        public required UserProfile Carol { get; init; }   // org B
        public ITimeProvider Time { get; } = TimerProviderMock.CreateTimerProvider();

        public PersonalAccessTokenService ServiceAs(UserProfile profile, Guid organizationId)
        {
            Operation.ScopeTo(organizationId);
            var auth = new Mock<IAuthorizationContext>();
            auth.Setup(a => a.CurrentProfile).Returns(profile);
            return new PersonalAccessTokenService(new IScopeManagerMock(), Time, Factory, auth.Object, Operation);
        }

        public async Task<PersonalAccessToken> ReadAsync(string publicId)
        {
            await using var db = Factory.CreateContext();
            return await db.PersonalAccessTokens.IgnoreQueryFilters().SingleAsync(t => t.PublicId == publicId);
        }
    }

    private static async Task<World> CreateWorldAsync()
    {
        var operation = new TestOperationContext();
        var factory = new TestRepositoryFactory(TestRepositoryFactory.NewDatabase(), operation);

        UserProfile Profile(string first) => new()
        {
            Id = Guid.NewGuid(), PublicId = IdGenerator.New(), ApplicationUserId = Guid.NewGuid(),
            FirstName = first, LastName = "Test", Email = $"{first.ToLowerInvariant()}@example.com",
            MiddleName = "", PhoneNumber = ""
        };

        var world = new World { Factory = factory, Operation = operation, Alice = Profile("Alice"), Bob = Profile("Bob"), Carol = Profile("Carol") };

        await using var db = factory.CreateContext();
        db.Organizations.AddRange(
            new Organization { Id = OrgA, PublicId = IdGenerator.New(), Name = "A", Code = "A", Path = "/a", Type = "Root" },
            new Organization { Id = OrgB, PublicId = IdGenerator.New(), Name = "B", Code = "B", Path = "/b", Type = "Root" });
        db.UserProfiles.AddRange(world.Alice, world.Bob, world.Carol);
        await db.SaveChangesAsync();
        return world;
    }

    private static async Task<PersonalAccessTokenCreateResult> IssueAsync(World world, UserProfile owner, Guid org, string name = "client", int? days = null)
    {
        var result = await world.ServiceAs(owner, org).CreateMyTokenAsync(new PersonalAccessTokenCreateRequest { Name = name, ExpiresInDays = days });
        return result.Result!;
    }

    // ---------- Issuing and listing ----------

    [Fact]
    public async Task create_returns_the_plaintext_once_and_stores_only_its_hash()
    {
        var world = await CreateWorldAsync();

        var created = await IssueAsync(world, world.Alice, OrgA, "Claude Desktop", days: 30);

        Assert.True(PersonalAccessTokenFormat.LooksLikeToken(created.PlainTextToken));
        Assert.Equal(created.PlainTextToken[..12], created.Token.Prefix);
        Assert.Equal(PersonalAccessTokenStatus.Active, created.Token.Status);

        var stored = await world.ReadAsync(created.Token.Id);
        Assert.Equal(PersonalAccessTokenFormat.Hash(created.PlainTextToken), stored.TokenHash);
        Assert.DoesNotContain(created.PlainTextToken, new[] { stored.TokenHash, stored.Prefix, stored.Name });
        Assert.Equal(world.Alice.Id, stored.UserProfileId);
        Assert.Equal(OrgA, stored.OrganizationId);
        Assert.Equal(world.Time.CurrentTime.AddDays(30), stored.ExpiresAt);
    }

    [Fact]
    public async Task create_without_an_organization_is_a_business_rule_error()
    {
        var world = await CreateWorldAsync();
        var service = world.ServiceAs(world.Alice, OrgA);
        world.Operation.PrimaryOrganizationId = null;

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.CreateMyTokenAsync(new PersonalAccessTokenCreateRequest { Name = "x1" }));
    }

    [Fact]
    public async Task a_user_lists_and_revokes_only_their_own_tokens()
    {
        var world = await CreateWorldAsync();
        var alices = await IssueAsync(world, world.Alice, OrgA, "alice");
        var bobs = await IssueAsync(world, world.Bob, OrgA, "bob");

        var aliceService = world.ServiceAs(world.Alice, OrgA);
        var mine = (await aliceService.GetMyTokensAsync(10, 0)).Result!;
        Assert.Equal(new[] { alices.Token.Id }, mine.Items.Select(t => t.Id));

        await Assert.ThrowsAsync<RecordNotFoundException>(() => aliceService.RevokeMyTokenAsync(bobs.Token.Id));

        var revoked = (await aliceService.RevokeMyTokenAsync(alices.Token.Id)).Result!;
        Assert.Equal(PersonalAccessTokenStatus.Revoked, revoked.Status);
        var stored = await world.ReadAsync(alices.Token.Id);
        Assert.NotNull(stored.RevokedAt);
        Assert.Equal(world.Alice.Id, stored.RevokedById);
    }

    [Fact]
    public async Task an_administrator_sees_and_revokes_tokens_only_in_their_organizations()
    {
        var world = await CreateWorldAsync();
        var bobs = await IssueAsync(world, world.Bob, OrgA, "bob");
        var carols = await IssueAsync(world, world.Carol, OrgB, "carol");

        var admin = world.ServiceAs(world.Alice, OrgA);
        var all = (await admin.GetTokensAsync(10, 0)).Result!;
        var bobsRow = Assert.Single(all.Items);
        Assert.Equal(bobs.Token.Id, bobsRow.Id);
        Assert.Equal("Bob Test", bobsRow.OwnerName);

        await Assert.ThrowsAsync<RecordNotFoundException>(() => admin.RevokeTokenAsync(carols.Token.Id));
        Assert.Equal(PersonalAccessTokenStatus.Revoked, (await admin.RevokeTokenAsync(bobs.Token.Id)).Result!.Status);
    }

    [Fact]
    public async Task an_administrator_with_no_organization_is_refused_rather_than_shown_everything()
    {
        var world = await CreateWorldAsync();
        await IssueAsync(world, world.Carol, OrgB);

        var admin = world.ServiceAs(world.Alice, OrgA);
        world.Operation.VisibleOrganizationIds = new HashSet<Guid>();

        await Assert.ThrowsAsync<ForbiddenException>(() => admin.GetTokensAsync(10, 0));
    }

    // ---------- Validation ----------

    private static (PersonalAccessTokenValidator Validator, Mock<UserManager<ApplicationUser>> Users) Validator(
        World world, UserProfile owner, IEnumerable<Guid> visibleOrganizations, bool lockedOut = false)
    {
        // Authentication runs before any organization is known: an empty visible set, no filter.
        world.Operation.PrimaryOrganizationId = null;
        world.Operation.VisibleOrganizationIds = new HashSet<Guid>();

        var user = new ApplicationUser { Id = owner.ApplicationUserId, Email = owner.Email, UserName = owner.Email };
        var users = new Mock<UserManager<ApplicationUser>>(Mock.Of<IUserStore<ApplicationUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);
        users.Setup(u => u.FindByIdAsync(owner.ApplicationUserId.ToString())).ReturnsAsync(user);
        users.Setup(u => u.IsLockedOutAsync(user)).ReturnsAsync(lockedOut);
        users.Setup(u => u.GetRolesAsync(user)).ReturnsAsync(new List<string> { "User" });

        var organizations = new Mock<IOrganizationContextResolver>();
        organizations.Setup(o => o.ResolveAsync(owner.ApplicationUserId)).ReturnsAsync(new OrganizationContextResult
        {
            PrimaryOrganizationId = visibleOrganizations.FirstOrDefault(),
            VisibleOrganizationIds = visibleOrganizations.ToHashSet()
        });

        return (new PersonalAccessTokenValidator(world.Factory, new TokenOwnerVerifier(users.Object, organizations.Object), world.Time, new IScopeManagerMock()), users);
    }

    [Fact]
    public async Task a_valid_token_authenticates_as_its_owner_in_its_organization()
    {
        var world = await CreateWorldAsync();
        var created = await IssueAsync(world, world.Alice, OrgA);
        var (validator, _) = Validator(world, world.Alice, new[] { OrgB, OrgA });

        var result = await validator.ValidateAsync(created.PlainTextToken);

        Assert.True(result.Succeeded, result.FailureReason);
        Assert.Equal(world.Alice.ApplicationUserId, result.Identity!.ApplicationUserId);
        Assert.Equal(OrgA, result.Identity.OrganizationId);
        Assert.Equal(created.Token.Id, result.Identity.TokenId);
        Assert.Equal(new[] { "User" }, result.Identity.Roles);
    }

    [Fact]
    public async Task a_revoked_token_is_refused()
    {
        var world = await CreateWorldAsync();
        var created = await IssueAsync(world, world.Alice, OrgA);
        await world.ServiceAs(world.Alice, OrgA).RevokeMyTokenAsync(created.Token.Id);
        var (validator, _) = Validator(world, world.Alice, new[] { OrgA });

        Assert.False((await validator.ValidateAsync(created.PlainTextToken)).Succeeded);
    }

    [Fact]
    public async Task an_expired_token_is_refused()
    {
        var world = await CreateWorldAsync();
        var created = await IssueAsync(world, world.Alice, OrgA, days: 1);
        await using (var db = world.Factory.CreateContext())
        {
            var row = await db.PersonalAccessTokens.IgnoreQueryFilters().SingleAsync();
            row.ExpiresAt = world.Time.CurrentTime.AddSeconds(-1);
            await db.SaveChangesAsync();
        }
        var (validator, _) = Validator(world, world.Alice, new[] { OrgA });

        var result = await validator.ValidateAsync(created.PlainTextToken);

        Assert.False(result.Succeeded);
        Assert.Contains("expired", result.FailureReason);
    }

    [Fact]
    public async Task a_token_whose_owner_left_its_organization_is_refused()
    {
        var world = await CreateWorldAsync();
        var created = await IssueAsync(world, world.Alice, OrgA);
        var (validator, _) = Validator(world, world.Alice, new[] { OrgB });

        Assert.False((await validator.ValidateAsync(created.PlainTextToken)).Succeeded);
    }

    [Fact]
    public async Task a_locked_out_owner_is_refused()
    {
        var world = await CreateWorldAsync();
        var created = await IssueAsync(world, world.Alice, OrgA);
        var (validator, _) = Validator(world, world.Alice, new[] { OrgA }, lockedOut: true);

        Assert.False((await validator.ValidateAsync(created.PlainTextToken)).Succeeded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("pat_tooshort")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.e30.sig")]
    [InlineData("pat_0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task an_unknown_or_malformed_token_is_refused(string token)
    {
        var world = await CreateWorldAsync();
        await IssueAsync(world, world.Alice, OrgA);
        var (validator, _) = Validator(world, world.Alice, new[] { OrgA });

        Assert.False((await validator.ValidateAsync(token)).Succeeded);
    }

    // ---------- Claims ----------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task a_bound_organization_is_the_whole_scope_and_an_unseen_one_grants_nothing(bool visible)
    {
        var world = await CreateWorldAsync();
        var userId = Guid.NewGuid();
        var resolver = new Mock<IOrganizationContextResolver>();
        resolver.Setup(r => r.ResolveAsync(userId)).ReturnsAsync(new OrganizationContextResult
        {
            PrimaryOrganizationId = OrgA,
            VisibleOrganizationIds = visible ? new HashSet<Guid> { OrgA, OrgB } : new HashSet<Guid> { OrgA }
        });
        await using var repository = world.Factory.Create();
        var transformation = new PermissionClaimsTransformation(repository, resolver.Object);

        var principal = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[]
        {
            new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString()),
            new System.Security.Claims.Claim(PermissionClaimsTransformation.BoundOrganizationClaimType, OrgB.ToString()),
        }, "Test"));
        await transformation.TransformAsync(principal);

        var primary = principal.FindFirst(PermissionClaimsTransformation.PrimaryOrganizationClaimType)?.Value;
        var visibleClaims = principal.FindAll(PermissionClaimsTransformation.VisibleOrganizationClaimType).Select(c => c.Value).ToList();
        if (visible)
        {
            Assert.Equal(OrgB.ToString(), primary);
            Assert.Equal(new[] { OrgB.ToString() }, visibleClaims);   // not A, though the user sees A
        }
        else
        {
            // No fallback to the user's own organization: that is the access the binding denies.
            Assert.Null(primary);
            Assert.Empty(visibleClaims);
            Assert.Empty(principal.FindAll(PermissionClaimsTransformation.PermissionClaimType));
        }
    }

    [Fact]
    public void generated_tokens_are_unique_and_recognizable()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => PersonalAccessTokenFormat.Generate()).ToList();

        Assert.Equal(tokens.Count, tokens.Distinct().Count());
        Assert.All(tokens, t => Assert.True(PersonalAccessTokenFormat.LooksLikeToken(t)));
        Assert.All(tokens, t => Assert.Equal(64, PersonalAccessTokenFormat.Hash(t).Length));
    }
}
