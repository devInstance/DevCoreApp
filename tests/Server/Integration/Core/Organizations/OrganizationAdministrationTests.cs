using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Organizations;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.Organizations;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Organizations;

/// <summary>Which organizations an administrator can see, change, and place below which others.</summary>
public class OrganizationAdministrationTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;

    public OrganizationAdministrationTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IOrganizationService Organizations(IServiceProvider sp) => sp.GetRequiredService<IOrganizationService>();

    private static OrganizationItem New(string? code = null) =>
        new() { Name = "New", Code = code ?? "N" + Guid.NewGuid().ToString("N")[..10], Type = "Family" };

    private static Task NotFound(Func<Task> action) => Assert.ThrowsAsync<RecordNotFoundException>(action);
    private static Task Forbidden(Func<Task> action) => Assert.ThrowsAsync<ForbiddenException>(action);

    [Fact]
    public async Task Another_organization_is_not_found_by_list_or_id()
    {
        var world = await AdminWorld.CreateAsync(_pg);

        await world.AsAsync(world.AdminA, async sp =>
        {
            var service = Organizations(sp);
            Assert.Equal([world.IdA], (await service.GetTreeAsync()).Result!.Select(o => o.Id));
            var list = (await service.GetAllAsync(100, 0)).Result!;
            Assert.Equal([world.IdA], list.Items.Select(o => o.Id));
            Assert.Equal(1, list.TotalCount);
            var mine = (await service.GetAsync(world.IdA)).Result!;
            Assert.Null(mine.ParentId); // the root is not visible either

            await NotFound(() => service.GetAsync(world.IdB));
            await NotFound(() => service.UpdateAsync(world.IdB, New()));
            await NotFound(() => service.ToggleActiveAsync(world.IdB));
            await NotFound(() => service.MoveAsync(world.IdB, world.IdA));
            await NotFound(() => service.MoveAsync(world.IdA, world.IdB));
            await NotFound(() => service.CreateAsync(New(), world.IdB));
            await Forbidden(() => service.CreateAsync(New(), null));
            await Forbidden(() => service.CreateAsync(New(), world.IdA)); // A, but not with its children

            mine.Name = "Renamed";
            Assert.Equal("Renamed", (await service.UpdateAsync(world.IdA, mine)).Result!.Name);
        });
    }

    [Fact]
    public async Task A_code_cannot_place_an_organization_below_another()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var admin = await world.AddUserAsync("tree", ApplicationRoles.Admin, (world.A, OrganizationAccessScope.WithChildren));

        await world.AsAsync(admin, async sp =>
        {
            var item = (await Organizations(sp).GetAsync(world.IdA)).Result!;
            item.Code = world.IdB + "/x";
            await Assert.ThrowsAsync<BadRequestException>(() => Organizations(sp).UpdateAsync(world.IdA, item));
            await Assert.ThrowsAsync<BadRequestException>(() => Organizations(sp).CreateAsync(New("../" + world.IdB), world.IdA));
        });
    }

    [Fact]
    public async Task Moving_needs_the_organization_and_the_new_parent_with_their_children()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var hidden = await world.AddChildAsync(world.A);
        // Sees A alone and B with children: moving A below B would hand over the hidden child of A.
        var admin = await world.AddUserAsync("mover", ApplicationRoles.Admin,
            (world.B, OrganizationAccessScope.WithChildren), (world.A, OrganizationAccessScope.Self));

        await world.AsAsync(admin, async sp =>
        {
            await NotFound(() => Organizations(sp).GetAsync(TwoOrganizations.PublicId(hidden)));
            await Forbidden(() => Organizations(sp).MoveAsync(world.IdA, world.IdB));
            await Forbidden(() => Organizations(sp).MoveAsync(world.IdB, world.IdA));
        });
    }

    [Fact]
    public async Task A_new_or_moved_organization_is_visible_at_once_to_those_above_it()
    {
        var world = await AdminWorld.CreateAsync(_pg);
        var admin = await world.AddUserAsync("tree", ApplicationRoles.Admin, (world.A, OrganizationAccessScope.WithChildren));
        await using var services = world.CreateServices();
        async Task<HashSet<Guid>> VisibleAsync()
        {
            await using var scope = services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<IOrganizationContextResolver>().ResolveAsync(admin.ApplicationUserId)).VisibleOrganizationIds;
        }
        Assert.Equal([world.A], await VisibleAsync()); // cached from here on

        var created = await world.AsAsync(admin, async sp => (await Organizations(sp).CreateAsync(New(), world.IdA)).Result!);
        var createdId = await IdAsync(created.Id);
        Assert.Equal(new HashSet<Guid> { world.A, createdId }, await VisibleAsync());

        await world.AsAsync(world.Owner, sp => Organizations(sp).MoveAsync(created.Id, world.IdB));
        Assert.Equal([world.A], await VisibleAsync());
    }

    [Fact]
    public async Task The_owner_manages_every_organization()
    {
        var world = await AdminWorld.CreateAsync(_pg);

        var root = await world.AsAsync(world.Owner, async sp =>
        {
            var service = Organizations(sp);
            Assert.Superset(new HashSet<string> { world.IdA, world.IdB }, (await service.GetTreeAsync()).Result!.Select(o => o.Id).ToHashSet());
            await service.ToggleActiveAsync(world.IdB);
            await service.MoveAsync(world.IdB, world.IdA);
            Assert.Equal(world.IdA, (await service.GetAsync(world.IdB)).Result!.ParentId);
            await service.CreateAsync(New(), world.IdB);
            return (await service.CreateAsync(New(), null)).Result!.Id;
        });

        // A second root is outside the Owner's tree, but still theirs to administer.
        await world.AsAsync(world.Owner, async sp => Assert.Equal(root, (await Organizations(sp).GetAsync(root)).Result!.Id));

        // Its administrator is not a system administrator, and cannot become one by sorting it first.
        var second = await world.AddUserAsync("second", ApplicationRoles.Admin, (await IdAsync(root), OrganizationAccessScope.WithChildren));
        await world.AsAsync(second, async sp =>
        {
            await NotFound(() => Organizations(sp).GetAsync(world.IdA));
            var item = (await Organizations(sp).GetAsync(root)).Result!;
            item.SortOrder = -1;
            await Forbidden(() => Organizations(sp).UpdateAsync(root, item));
        });
    }

    private async Task<Guid> IdAsync(string publicId)
    {
        await using var db = _pg.CreateContext();
        return await db.Organizations.Where(o => o.PublicId == publicId).Select(o => o.Id).SingleAsync(Ct);
    }
}
