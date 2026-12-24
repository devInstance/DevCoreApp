using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.Authentication;

/// <summary>
/// Transforms the ClaimsPrincipal on each authenticated request to inject
/// permission claims resolved from the database.
///
/// Flow:
///   1. Read role claims already present on the principal (from Identity cookie)
///   2. Query RolePermissions to collect all permission keys for those roles
///   3. Query UserPermissionOverrides to apply per-user grants and denials
///   4. For an API-key principal, intersect with the key's scopes (a key never exceeds its owner)
///   5. Resolve the user's organizations, narrowed to the credential's own organization when it has one
///   6. Add Permission:{key} claims for each effective permission, and the org claims
///   7. Stamp a PermissionsLoaded sentinel claim to skip on subsequent calls
///
/// Registered as IClaimsTransformation — ASP.NET Core calls TransformAsync
/// on every authentication. The sentinel claim prevents repeated DB queries
/// within the same request scope.
/// </summary>
public class PermissionClaimsTransformation : IClaimsTransformation
{
    public const string PermissionClaimType = PermissionClaims.Type;
    public const string PermissionsLoadedClaimType = "PermissionsLoaded";
    public const string VisibleOrganizationClaimType = "VisibleOrganization";
    public const string PrimaryOrganizationClaimType = "PrimaryOrganization";

    /// <summary>
    /// Set by an authentication handler whose credential belongs to one organization (a personal access
    /// token, a connected app). That organization becomes the primary one for the request, and the visible
    /// set is narrowed to it and those of its sub-organizations the user can see. An organization the user
    /// can no longer see gives no permissions and no organizations; the token validators already refuse
    /// such a token, so this is the backstop.
    /// </summary>
    public const string BoundOrganizationClaimType = "BoundOrganization";

    private readonly IQueryRepository _repository;
    private readonly IOrganizationContextResolver _orgResolver;

    public PermissionClaimsTransformation(
        IQueryRepository repository,
        IOrganizationContextResolver orgResolver)
    {
        _repository = repository;
        _orgResolver = orgResolver;
    }

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not ClaimsIdentity identity || !identity.IsAuthenticated)
            return principal;

        // Skip if already transformed in this request
        if (principal.HasClaim(c => c.Type == PermissionsLoadedClaimType))
            return principal;

        var userIdString = identity.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdString) || !Guid.TryParse(userIdString, out var userId))
            return principal;

        // 1. Collect role names from existing claims
        var roleNames = identity.Claims
            .Where(c => c.Type == identity.RoleClaimType)
            .Select(c => c.Value)
            .ToList();

        // 2. Resolve permission keys from role-permission mappings
        var permissionKeys = new HashSet<string>();

        if (roleNames.Count > 0)
        {
            var rolePermissionKeys = await _repository.GetRolePermissionQuery(null!)
                .GetPermissionKeysForRoleNamesAsync(roleNames);

            foreach (var key in rolePermissionKeys)
            {
                permissionKeys.Add(key);
            }
        }

        // 3. Apply user-level overrides (grants and denials)
        var overrides = await _repository.GetUserPermissionOverrideQuery(null!)
            .ByUserId(userId)
            .IncludePermission()
            .Select()
            .ToListAsync();

        foreach (var ov in overrides)
        {
            if (ov.IsGranted)
                permissionKeys.Add(ov.Permission!.Key);
            else
                permissionKeys.Remove(ov.Permission!.Key);
        }

        // 4. An API key acts for its owner but never beyond them: its effective permissions are the
        //    key's scopes intersected with the owner's current permissions. Scopes are a snapshot
        //    taken at creation, so without the intersection a key would keep permissions the owner
        //    has since lost, and a requested scope the owner never had would be honored.
        var apiKeyIdClaim = identity.FindFirst("ApiKeyId")?.Value;
        if (!string.IsNullOrEmpty(apiKeyIdClaim))
        {
            var apiKey = await _repository.GetApiKeyQuery(null!)
                .ByPublicId(apiKeyIdClaim)
                .Select()
                .FirstOrDefaultAsync();

            permissionKeys.IntersectWith(apiKey?.Scopes?
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => k.Trim()) ?? Enumerable.Empty<string>());
        }

        // 5. Resolve the organizations; a bound credential the user can no longer use gets nothing at all,
        //    never the user's own context, which is the access the binding exists to deny.
        var organizations = await ResolveOrganizationsAsync(identity, userId);
        if (organizations == null)
        {
            identity.AddClaim(new Claim(PermissionsLoadedClaimType, "true"));
            return principal;
        }

        // 6. Add permission and organization claims
        foreach (var key in permissionKeys)
        {
            identity.AddClaim(new Claim(PermissionClaimType, key));
        }

        AddOrganizationClaims(identity, organizations.Value.Primary, organizations.Value.Visible);

        // 7. Mark as loaded
        identity.AddClaim(new Claim(PermissionsLoadedClaimType, "true"));

        return principal;
    }

    private async Task<(Guid? Primary, IEnumerable<Guid> Visible)?> ResolveOrganizationsAsync(ClaimsIdentity identity, Guid userId)
    {
        var context = await _orgResolver.ResolveAsync(userId);

        var bound = identity.FindFirst(BoundOrganizationClaimType)?.Value;
        if (bound == null)
            return (context.PrimaryOrganizationId, context.VisibleOrganizationIds);

        if (!Guid.TryParse(bound, out var boundId) || !context.VisibleOrganizationIds.Contains(boundId))
            return null;

        var visible = context.VisibleOrganizationIds.ToList();
        var organizations = await _repository.GetOrganizationsQuery(null!)
            .Select()
            .Where(o => visible.Contains(o.Id))
            .Select(o => new { o.Id, o.Path })
            .ToListAsync();
        var prefix = organizations.First(o => o.Id == boundId).Path + "/";

        return (boundId, organizations
            .Where(o => o.Id == boundId || o.Path.StartsWith(prefix, StringComparison.Ordinal))
            .Select(o => o.Id));
    }

    private static void AddOrganizationClaims(ClaimsIdentity identity, Guid? primary, IEnumerable<Guid> visible)
    {
        if (primary.HasValue)
            identity.AddClaim(new Claim(PrimaryOrganizationClaimType, primary.Value.ToString()));

        foreach (var orgId in visible)
            identity.AddClaim(new Claim(VisibleOrganizationClaimType, orgId.ToString()));
    }
}
