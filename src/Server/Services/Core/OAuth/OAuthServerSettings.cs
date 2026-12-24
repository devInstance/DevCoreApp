using System;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// The MCP endpoint's OAuth authorization server (<c>Mcp:OAuth</c>; see docs/mcp-oauth-plan.md).
/// The host binds it and fills <see cref="Resource"/> from <c>Mcp:Path</c>.
/// </summary>
public class OAuthServerSettings
{
    public const string SectionName = "Mcp:OAuth";

    /// <summary>Requires <c>Mcp:Enabled</c>. Nothing OAuth is mapped while false.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The public origin, e.g. <c>https://app.example.com</c>. Never derived from the request: behind a
    /// proxy the request's scheme and host are not the public ones, and clients reject metadata whose
    /// issuer does not match.
    /// </summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>The protected resource (the MCP endpoint's absolute URL). Set by the host, not configured.</summary>
    public string Resource { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Lifetime of each refresh token; it slides, because every refresh issues a new one.</summary>
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(30);

    /// <summary>How long the user has to sign in and approve on the consent page.</summary>
    public TimeSpan AuthorizationRequestLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>How long an issued authorization code can be exchanged.</summary>
    public TimeSpan CodeLifetime { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// When non-empty, the only hosts a client may register a non-loopback redirect URI for (exact,
    /// case-insensitive). Loopback redirects are always allowed: they reach only the user's own machine.
    /// </summary>
    public string[] AllowedRedirectHosts { get; set; } = [];

    /// <summary>Client registrations accepted per remote address per hour (open registration, D2).</summary>
    public int RegistrationsPerHour { get; set; } = 20;

    /// <summary>Requests to the authorize, token and revoke endpoints accepted per remote address per minute.</summary>
    public int RequestsPerMinute { get; set; } = 60;
}
