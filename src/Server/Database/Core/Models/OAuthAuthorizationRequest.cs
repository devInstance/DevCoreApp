using System;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;

namespace DevInstance.DevCoreApp.Server.Database.Core.Models;

/// <summary>
/// One run through <c>/oauth/authorize</c>: created when the client sends the user's browser to the
/// authorization endpoint, approved (or denied) by the user on the consent page, and redeemed once
/// at the token endpoint for the code it carries.
///
/// <b>Not organization-scoped</b>: it is created anonymously, before anyone has signed in. The
/// organization the user picks is recorded in <see cref="OrganizationId"/> on approval and copied to
/// the <see cref="OAuthGrant"/>. Rows are found only by public id (the consent page) or by code hash
/// (the token endpoint), never listed.
/// </summary>
public class OAuthAuthorizationRequest : DatabaseObject
{
    public Guid OAuthClientId { get; set; }
    public OAuthClient? OAuthClient { get; set; }

    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>The client's opaque <c>state</c>, returned unchanged with the code.</summary>
    public string? State { get; set; }

    /// <summary>PKCE <c>code_challenge</c> (S256 only).</summary>
    public string CodeChallenge { get; set; } = string.Empty;

    public string Scope { get; set; } = string.Empty;

    /// <summary>RFC 8707 <c>resource</c>, when the client sent one.</summary>
    public string? Resource { get; set; }

    /// <summary>UTC; the consent page refuses the request after this.</summary>
    public DateTime ExpiresAt { get; set; }

    // ---- Set on approval ----

    public Guid? UserProfileId { get; set; }
    public UserProfile? UserProfile { get; set; }

    /// <summary>The organization the user bound the connection to.</summary>
    public Guid? OrganizationId { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public DateTime? DeniedAt { get; set; }

    /// <summary>SHA-256 of the authorization code.</summary>
    [AuditExclude]
    public string? CodeHash { get; set; }

    /// <summary>UTC; the code is refused after this.</summary>
    public DateTime? CodeExpiresAt { get; set; }

    // ---- Set on redemption ----

    public DateTime? RedeemedAt { get; set; }

    /// <summary>The grant the code produced — revoked if the code is ever presented again.</summary>
    public Guid? OAuthGrantId { get; set; }
}
