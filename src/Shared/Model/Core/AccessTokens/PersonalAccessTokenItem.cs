using System;
using System.ComponentModel.DataAnnotations;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;

/// <summary>
/// A personal access token as listed to its owner (<c>api/me/access-tokens</c>) or to an
/// administrator (<c>api/access-tokens</c>). Never carries the token itself.
/// </summary>
public class PersonalAccessTokenItem : IModelItem
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>The first characters of the token, to tell tokens apart.</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>UTC; null = never.</summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>UTC, approximate (recorded at most once a minute).</summary>
    public DateTime? LastUsedAt { get; set; }

    public DateTime CreateDate { get; set; }

    public DateTime? RevokedAt { get; set; }

    /// <summary><see cref="PersonalAccessTokenStatus"/>: Active, Expired or Revoked, decided on the server.</summary>
    public string Status { get; set; } = PersonalAccessTokenStatus.Active;

    public string? OwnerName { get; set; }

    public string? OwnerEmail { get; set; }
}
