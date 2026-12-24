using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Services.Core.Seeding;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Data;

/// <summary>The schema on a real PostgreSQL database built from the migrations.</summary>
public class MigrationTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;

    public MigrationTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    [Fact]
    public async Task Migrations_cover_the_whole_model()
    {
        await using var db = _pg.CreateContext();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Seeding_twice_keeps_one_root_organization()
    {
        await using (var db = _pg.CreateContext())
            await new OrganizationDataSeeder(db).SeedAsync(TestContext.Current.CancellationToken);

        await using var check = _pg.CreateContext();
        Assert.Equal(1, await check.Organizations.CountAsync(o => o.ParentId == null, TestContext.Current.CancellationToken));
    }
}
