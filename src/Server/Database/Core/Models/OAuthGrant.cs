using System;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;

namespace DevInstance.DevCoreApp.Server.Database.Core.Models;

/// <summary>
/// A user's approval of one OAuth client in one organization — the "connected app" a user sees and
/// revokes. Its tokens act as that user, with that organization as the request's whole scope,
/// exactly as a <see cref="PersonalAccessToken"/> does.
///
/// <see cref="OrganizationId"/> is the one the user picked on the consent page; the service assigns
/// it explicitly, so <c>OrganizationStampInterceptor</c> leaves it alone.
/// </summary>
public class OAuthGrant : DatabaseObject, IOrganizationScoped
{
    public Guid OAuthClientId { get; set; }
    public OAuthClient? OAuthClient { get; set; }

    public Guid UserProfileId { get; set; }
    public UserProfile? UserProfile { get; set; }

    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public string Scope { get; set; } = string.Empty;

    /// <summary>UTC, approximate: written at most once a minute, outside the audit trail.</summary>
    public DateTime? LastUsedAt { get; set; }

    /// <summary>UTC; set once, never cleared. Revoking the grant kills every token it issued.</summary>
    public DateTime? RevokedAt { get; set; }

    /// <summary>The user or administrator who revoked it; null when the server did (code or refresh-token replay).</summary>
    public Guid? RevokedById { get; set; }
    public UserProfile? RevokedBy { get; set; }
}
