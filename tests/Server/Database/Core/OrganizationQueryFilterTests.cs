using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using Microsoft.EntityFrameworkCore;
using Xunit;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Tests.Server.Database.Core;

public class OrganizationQueryFilterTests
{
    private static readonly Guid RootOrgId = Guid.NewGuid();
    private static readonly Guid EastRegionId = Guid.NewGuid();
    private static readonly Guid WestRegionId = Guid.NewGuid();
    private static readonly Guid NewYorkId = Guid.NewGuid();
    private static readonly Guid BostonId = Guid.NewGuid();
    private static readonly Guid LosAngelesId = Guid.NewGuid();

    private readonly TestOperationContext _operationContext;
    private readonly DbContextOptions _options;

    public OrganizationQueryFilterTests()
    {
        _operationContext = new TestOperationContext();
        _options = new DbContextOptionsBuilder()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        // Inserts are not filtered, so seeding needs no scope
        using var seedCtx = CreateContext();
        SeedOrganizations(seedCtx);
        SeedTestEntities(seedCtx);
        seedCtx.SaveChanges();
    }

    private TestApplicationDbContext CreateContext()
    {
        return new TestApplicationDbContext(_options, _operationContext);
    }

    private static void SeedOrganizations(TestApplicationDbContext ctx)
    {
        ctx.Organizations.AddRange(
            new Organization { Id = RootOrgId, PublicId = "root", Name = "Acme Corp", Code = "ACME", Level = 0, Path = "/ACME", Type = "Company", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new Organization { Id = EastRegionId, PublicId = "east", Name = "East Region", Code = "EAST", ParentId = RootOrgId, Level = 1, Path = "/ACME/EAST", Type = "Region", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new Organization { Id = WestRegionId, PublicId = "west", Name = "West Region", Code = "WEST", ParentId = RootOrgId, Level = 1, Path = "/ACME/WEST", Type = "Region", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new Organization { Id = NewYorkId, PublicId = "nyc", Name = "New York Office", Code = "NYC", ParentId = EastRegionId, Level = 2, Path = "/ACME/EAST/NYC", Type = "Office", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new Organization { Id = BostonId, PublicId = "bos", Name = "Boston Office", Code = "BOS", ParentId = EastRegionId, Level = 2, Path = "/ACME/EAST/BOS", Type = "Office", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new Organization { Id = LosAngelesId, PublicId = "la", Name = "Los Angeles Office", Code = "LA", ParentId = WestRegionId, Level = 2, Path = "/ACME/WEST/LA", Type = "Office", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow }
        );
    }

    private static void SeedTestEntities(TestApplicationDbContext ctx)
    {
        ctx.TestScopedEntities.AddRange(
            new TestScopedEntity { Id = Guid.NewGuid(), PublicId = "e1", Title = "East HQ Report", OrganizationId = EastRegionId, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new TestScopedEntity { Id = Guid.NewGuid(), PublicId = "e2", Title = "NYC Invoice", OrganizationId = NewYorkId, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new TestScopedEntity { Id = Guid.NewGuid(), PublicId = "e3", Title = "Boston Invoice", OrganizationId = BostonId, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new TestScopedEntity { Id = Guid.NewGuid(), PublicId = "e4", Title = "West HQ Report", OrganizationId = WestRegionId, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow },
            new TestScopedEntity { Id = Guid.NewGuid(), PublicId = "e5", Title = "LA Invoice", OrganizationId = LosAngelesId, CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow }
        );
    }

    [Fact]
    public async Task WithChildrenScope_EastRegion_SeesEastNewYorkBoston_NotWest()
    {
        // Arrange: User with WithChildren scope on East Region
        _operationContext.VisibleOrganizationIds = new HashSet<Guid> { EastRegionId, NewYorkId, BostonId };
        _operationContext.PrimaryOrganizationId = EastRegionId;

        // Act
        using var ctx = CreateContext();
        var results = await ctx.TestScopedEntities.ToListAsync();

        // Assert
        Assert.Equal(3, results.Count);
        Assert.Contains(results, e => e.Title == "East HQ Report");
        Assert.Contains(results, e => e.Title == "NYC Invoice");
        Assert.Contains(results, e => e.Title == "Boston Invoice");
        Assert.DoesNotContain(results, e => e.Title == "West HQ Report");
        Assert.DoesNotContain(results, e => e.Title == "LA Invoice");
    }

    [Fact]
    public async Task SelfScope_NewYorkOnly_SeesOnlyNewYork()
    {
        // Arrange: User with Self scope on New York only
        _operationContext.VisibleOrganizationIds = new HashSet<Guid> { NewYorkId };
        _operationContext.PrimaryOrganizationId = NewYorkId;

        // Act
        using var ctx = CreateContext();
        var results = await ctx.TestScopedEntities.ToListAsync();

        // Assert
        Assert.Single(results);
        Assert.Equal("NYC Invoice", results[0].Title);
    }

    [Fact]
    public async Task RootScope_SeesAllEntities()
    {
        // Arrange: Top admin with WithChildren scope on root — sees everything
        _operationContext.VisibleOrganizationIds = new HashSet<Guid>
        {
            RootOrgId, EastRegionId, WestRegionId, NewYorkId, BostonId, LosAngelesId
        };

        // Act
        using var ctx = CreateContext();
        var results = await ctx.TestScopedEntities.ToListAsync();

        // Assert
        Assert.Equal(5, results.Count);
    }

    [Fact]
    public async Task EmptyVisibleOrgs_SeesNothing()
    {
        // Arrange: a user without an organization
        _operationContext.VisibleOrganizationIds = new HashSet<Guid>();

        // Act
        using var ctx = CreateContext();
        var results = await ctx.TestScopedEntities.ToListAsync();

        // Assert: "no access" is not "system access"
        Assert.Empty(results);
        Assert.False(await ctx.TestScopedEntities.AnyAsync(e => e.PublicId == "e2"));
    }

    [Fact]
    public async Task NullVisibleOrgs_SeesNothing()
    {
        // Arrange: a context that resolved no organizations at all
        _operationContext.VisibleOrganizationIds = null;

        // Act
        using var ctx = CreateContext();
        var results = await ctx.TestScopedEntities.ToListAsync();

        // Assert: "no access" is not "system access"
        Assert.Empty(results);
        Assert.False(await ctx.TestScopedEntities.AnyAsync(e => e.PublicId == "e2"));
    }

    [Fact]
    public async Task SystemScope_SeesAllEntities_AndOnlyInItsOwnContext()
    {
        _operationContext.VisibleOrganizationIds = new HashSet<Guid> { NewYorkId };
        using var before = CreateContext();

        using (var system = new TestApplicationDbContext(_options, new SystemScopeOperationContext(_operationContext)))
        {
            Assert.Equal(5, await system.TestScopedEntities.CountAsync());

            // Off everywhere else, even while the system context is open.
            Assert.Equal(1, await before.TestScopedEntities.CountAsync());
        }

        using var after = CreateContext();
        Assert.Equal(1, await after.TestScopedEntities.CountAsync());
        Assert.False(((IOperationContext)_operationContext).IsSystemScope);
    }

    [Fact]
    public async Task NonScopedEntities_NotAffectedByFilter()
    {
        // Arrange: Even with a restricted scope, Organization (not IOrganizationScoped) is unfiltered
        _operationContext.VisibleOrganizationIds = new HashSet<Guid> { NewYorkId };

        // Act
        using var ctx = CreateContext();
        var orgs = await ctx.Organizations.ToListAsync();

        // Assert: All 6 organizations visible — Organization is not IOrganizationScoped
        Assert.Equal(6, orgs.Count);
    }
}
