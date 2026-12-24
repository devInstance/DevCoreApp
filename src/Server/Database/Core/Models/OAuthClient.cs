using System;
using System.Collections.Generic;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;

namespace DevInstance.DevCoreApp.Server.Database.Core.Models;

/// <summary>
/// An OAuth client that registered itself with the MCP authorization server (dynamic client
/// registration, RFC 7591) — Claude.ai, Claude Desktop, the MCP Inspector.
///
/// <b>Not organization-scoped, on purpose.</b> Registration is anonymous: it happens before any user
/// signs in, so there is no organization to stamp, and a client is shared by every user who connects
/// it. The row carries no business data — only what the client said about itself. Who connected it,
/// and to which organization, is an <see cref="OAuthGrant"/>, which is scoped.
///
/// Everything here is self-declared and unverified; the consent screen says so.
/// </summary>
public class OAuthClient : DatabaseObject
{
    /// <summary>The public <c>client_id</c>; random, never the primary key.</summary>
    public string ClientId { get; set; } = string.Empty;

    public string ClientName { get; set; } = string.Empty;

    public string? ClientUri { get; set; }

    /// <summary>Registered redirect URIs; <c>/oauth/authorize</c> requires an exact match.</summary>
    public List<string> RedirectUris { get; set; } = new();

    /// <summary><c>none</c>, <c>client_secret_post</c> or <c>client_secret_basic</c>.</summary>
    public string TokenEndpointAuthMethod { get; set; } = string.Empty;

    /// <summary>SHA-256 of the client secret; null for a public client (<c>none</c>).</summary>
    [AuditExclude]
    public string? ClientSecretHash { get; set; }

    /// <summary>UTC, approximate: when a token was last issued to it. Drives the cleanup of abandoned registrations.</summary>
    public DateTime? LastUsedAt { get; set; }
}
