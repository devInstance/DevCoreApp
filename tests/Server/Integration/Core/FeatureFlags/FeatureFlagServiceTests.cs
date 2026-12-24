using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.FeatureFlags;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.FeatureFlags;

public class FeatureFlagServiceTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;

    public FeatureFlagServiceTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static FeatureFlag Flag(string name, bool enabled, int? rollout = null, Guid? organization = null) => new()
    {
        Id = Guid.NewGuid(), PublicId = Guid.NewGuid().ToString("N"), Name = name, IsEnabled = enabled,
        RolloutPercentage = rollout, OrganizationId = organization, IsActive = true,
        CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow,
    };

    [Fact]
    public async Task The_list_holds_the_flags_that_are_on_for_the_caller()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var db = _pg.CreateContext())
        {
            db.FeatureFlags.AddRange(
                Flag("On", true),
                Flag("Off", false),
                Flag("OffDespiteRollout", false, rollout: 100),
                Flag("OnlyHere", false), Flag("OnlyHere", true, organization: _pg.RootOrganizationId),
                Flag("NotHere", true), Flag("NotHere", false, organization: _pg.RootOrganizationId));
            await db.SaveChangesAsync(ct);
        }

        await using var services = _pg.CreateServices();
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BackgroundOperationContext>().PrimaryOrganizationId = _pg.RootOrganizationId;
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new FeatureFlagService(new IScopeManagerMock(),
            services.GetRequiredService<IQueryRepositoryFactory>(), scope.ServiceProvider.GetRequiredService<IOperationContext>(), cache);

        var enabled = await service.GetEnabledFlagsAsync();

        Assert.Equal(["On", "OnlyHere"], enabled);
        foreach (var name in new[] { "On", "Off", "OffDespiteRollout", "OnlyHere", "NotHere", "Unknown" })
            Assert.Equal(enabled.Contains(name), await service.IsEnabledAsync(name));

        // A new flag appears once the cache is invalidated, which the admin service does on every change.
        await using (var db = _pg.CreateContext())
        {
            db.FeatureFlags.Add(Flag("Added", true));
            await db.SaveChangesAsync(ct);
        }
        service.InvalidateCache("Added");
        Assert.Contains("Added", await service.GetEnabledFlagsAsync());
    }
}
