using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

/// <summary>
/// An approved OAuth connection ("connected app"), as listed to its owner
/// (<c>api/me/oauth-grants</c>) or to an administrator. Never carries a token.
/// </summary>
public class OAuthGrantItem : IModelItem
{
    public string Id { get; set; } = string.Empty;

    /// <summary>The name the client registered with — self-declared, unverified.</summary>
    public string ClientName { get; set; } = string.Empty;

    public string? ClientUri { get; set; }

    public string? OrganizationName { get; set; }

    public string Scope { get; set; } = string.Empty;

    public DateTime CreateDate { get; set; }

    /// <summary>UTC, approximate (recorded at most once a minute).</summary>
    public DateTime? LastUsedAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    /// <summary><see cref="OAuthGrantStatus"/>.</summary>
    public string Status { get; set; } = OAuthGrantStatus.Active;

    public string? OwnerName { get; set; }

    public string? OwnerEmail { get; set; }
}
