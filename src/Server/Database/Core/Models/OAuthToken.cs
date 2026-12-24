using System;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;

namespace DevInstance.DevCoreApp.Server.Database.Core.Models;

public enum OAuthTokenKind
{
    Access = 0,
    Refresh = 1
}

/// <summary>
/// An access or refresh token of an <see cref="OAuthGrant"/>. Opaque: only the SHA-256 of the
/// plaintext is stored, as for personal access tokens, so a token is checked by one lookup and
/// revoking its grant takes effect on the next request.
///
/// A refresh token is spent on use: <see cref="ConsumedAt"/> is set and <see cref="ReplacedById"/>
/// points at its successor. A spent refresh token presented again after the rotation grace revokes
/// the grant (reuse detection).
///
/// Carries its own <see cref="OrganizationId"/> (the grant's): scoping does not cascade through
/// navigations.
/// </summary>
public class OAuthToken : DatabaseObject, IOrganizationScoped
{
    public Guid OAuthGrantId { get; set; }
    public OAuthGrant? OAuthGrant { get; set; }

    public Guid OrganizationId { get; set; }

    public OAuthTokenKind Kind { get; set; }

    [AuditExclude]
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>UTC.</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>UTC; refresh tokens only — when it was exchanged for a new pair.</summary>
    public DateTime? ConsumedAt { get; set; }

    /// <summary>The refresh token that replaced this one.</summary>
    public Guid? ReplacedById { get; set; }
}
