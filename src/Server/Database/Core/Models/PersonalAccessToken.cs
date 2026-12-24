using System;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;

namespace DevInstance.DevCoreApp.Server.Database.Core.Models;

/// <summary>
/// A credential a user issues to an external client (an AI client on the MCP endpoint) to act as
/// themselves. Belongs to one user and one organization — the organization the user was working in
/// when it was created, stamped by <c>OrganizationStampInterceptor</c> — and authenticates as that
/// user with that organization as the primary one.
///
/// Only <see cref="TokenHash"/> (SHA-256 of the plaintext) is stored; the plaintext is returned
/// once, by the create call. <see cref="Prefix"/> is the first characters of the plaintext, kept
/// so a user can tell their tokens apart.
/// </summary>
public class PersonalAccessToken : DatabaseObject, IOrganizationScoped
{
    public string Name { get; set; } = string.Empty;

    [AuditExclude]
    public string TokenHash { get; set; } = string.Empty;

    public string Prefix { get; set; } = string.Empty;

    public Guid UserProfileId { get; set; }
    public UserProfile? UserProfile { get; set; }

    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    /// <summary>UTC; null = never expires.</summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>
    /// UTC, approximate: written at most once a minute and outside the audit trail (it is usage
    /// telemetry, not a change to the token).
    /// </summary>
    public DateTime? LastUsedAt { get; set; }

    /// <summary>UTC; set once, never cleared.</summary>
    public DateTime? RevokedAt { get; set; }

    /// <summary>Who revoked it — the owner, or an administrator of the organization.</summary>
    public Guid? RevokedById { get; set; }
    public UserProfile? RevokedBy { get; set; }
}
