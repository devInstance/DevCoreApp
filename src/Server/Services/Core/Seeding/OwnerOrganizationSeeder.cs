using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.Seeding;

/// <summary>
/// Gives every Owner without an organization the root one with its children, as <c>/setup</c> does.
/// Installations set up before that assignment existed have such owners, and without it they see no
/// organization-scoped data. Idempotent: an Owner with any assignment is left alone.
/// </summary>
public class OwnerOrganizationSeeder : IDataSeeder
{
    private readonly ApplicationDbContext _db;

    /// <summary>After the organizations (10) and roles (20).</summary>
    public int Order => 25;

    public OwnerOrganizationSeeder(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var ownerRoleIds = _db.Roles.Where(r => r.Name == ApplicationRoles.Owner).Select(r => r.Id);
        var owners = await _db.Users
            .Where(u => _db.UserRoles.Any(ur => ur.UserId == u.Id && ownerRoleIds.Contains(ur.RoleId))
                        && !_db.UserOrganizations.Any(uo => uo.UserId == u.Id))
            .ToListAsync(cancellationToken);
        if (owners.Count == 0)
            return;

        var rootOrganizationId = await _db.Organizations
            .Where(o => o.ParentId == null)
            .OrderBy(o => o.SortOrder)
            .ThenBy(o => o.CreateDate)
            .Select(o => (Guid?)o.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (rootOrganizationId == null)
            return;

        foreach (var owner in owners)
        {
            _db.UserOrganizations.Add(new UserOrganization
            {
                Id = Guid.NewGuid(),
                UserId = owner.Id,
                OrganizationId = rootOrganizationId.Value,
                Scope = OrganizationAccessScope.WithChildren,
                IsPrimary = true
            });
            owner.PrimaryOrganizationId = rootOrganizationId;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}
