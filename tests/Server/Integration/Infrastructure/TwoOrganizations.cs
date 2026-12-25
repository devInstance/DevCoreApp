using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using Microsoft.Extensions.DependencyInjection;

namespace DevInstance.DevCoreApp.Integration.Tests.Infrastructure;

/// <summary>Two unrelated organizations below the root, each with one user who sees only that organization.</summary>
public sealed class TwoOrganizations
{
    public Guid A { get; } = Guid.NewGuid();
    public Guid B { get; } = Guid.NewGuid();
    public required UserProfile UserA { get; init; }
    public required UserProfile UserB { get; init; }

    public static string PublicId(Guid id) => "o" + id.ToString("N")[..12];

    public static async Task<TwoOrganizations> CreateAsync(PostgresDatabase pg)
    {
        var world = new TwoOrganizations { UserA = NewProfile("a"), UserB = NewProfile("b") };
        await using var db = pg.CreateContext();
        var root = await db.Organizations.FindAsync(pg.RootOrganizationId);
        foreach (var (id, profile) in new[] { (world.A, world.UserA), (world.B, world.UserB) })
        {
            var code = PublicId(id);
            db.Organizations.Add(new Organization
            {
                Id = id, PublicId = code, Name = code, Code = code, Type = "Family", ParentId = root!.Id, Level = 1,
                Path = $"{root.Path}/{code}", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
            });
            var user = new ApplicationUser
            {
                Id = profile.ApplicationUserId, UserName = profile.Email, NormalizedUserName = profile.Email.ToUpperInvariant(),
                Email = profile.Email, NormalizedEmail = profile.Email.ToUpperInvariant(), EmailConfirmed = true,
                SecurityStamp = Guid.NewGuid().ToString("N"), PrimaryOrganizationId = id
            };
            db.Users.Add(user);
            db.UserProfiles.Add(profile);
            db.UserOrganizations.Add(new UserOrganization
            {
                Id = Guid.NewGuid(), UserId = user.Id, OrganizationId = id, Scope = OrganizationAccessScope.Self, IsPrimary = true
            });
        }
        await db.SaveChangesAsync();
        return world;
    }

    private static UserProfile NewProfile(string name)
    {
        var id = Guid.NewGuid();
        return new UserProfile
        {
            Id = id, PublicId = PublicId(id), ApplicationUserId = Guid.NewGuid(), FirstName = name, MiddleName = "", LastName = "Test",
            PhoneNumber = "", Email = $"{name}-{id:N}@example.test", CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow
        };
    }

    /// <summary>Makes the scope act for a user who sees exactly these organizations; the first is primary. None: a user without one.</summary>
    public static void ActIn(IServiceProvider scope, params Guid[] organizations)
    {
        var context = scope.GetRequiredService<BackgroundOperationContext>();
        context.Reset();
        context.PrimaryOrganizationId = organizations.Length == 0 ? null : organizations[0];
        context.SetVisibleOrganizationIds(organizations);
    }
}
