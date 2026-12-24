using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

/// <summary>What the consent page shows for a pending authorization request (<c>api/oauth/requests/{id}</c>).</summary>
public class OAuthConsentItem
{
    public string RequestId { get; set; } = string.Empty;

    /// <summary>Self-declared by the client at registration; the page marks it unverified.</summary>
    public string ClientName { get; set; } = string.Empty;

    public string? ClientUri { get; set; }

    /// <summary>The host the authorization code will be sent to — what the user should check.</summary>
    public string RedirectHost { get; set; } = string.Empty;

    public string Scope { get; set; } = string.Empty;

    /// <summary>UTC; the request cannot be approved after this.</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>The organizations the connection can be bound to; the user's primary one is marked.</summary>
    public List<OAuthConsentOrganization> Organizations { get; set; } = new();
}
