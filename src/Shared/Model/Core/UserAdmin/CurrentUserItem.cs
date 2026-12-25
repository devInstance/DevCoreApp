using System;

namespace DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;

/// <summary>
/// Response of <c>GET api/me</c>: everything a client needs about the signed-in user to render
/// its shell. <see cref="Permissions"/> is for hiding UI only — every endpoint enforces its own
/// permission policy on the server.
/// </summary>
public class CurrentUserItem
{
    public UserProfileItem Profile { get; set; }

    public string[] Roles { get; set; } = Array.Empty<string>();

    /// <summary>Effective permission keys (<c>Module.Entity.Action</c>) after role grants and user overrides.</summary>
    public string[] Permissions { get; set; } = Array.Empty<string>();

    /// <summary>
    /// The user administers the whole installation and not only their organizations, so the UI offers role
    /// definitions and system settings. For hiding UI only; the server checks it on each request.
    /// </summary>
    public bool IsSystemAdministrator { get; set; }

    /// <summary>
    /// Names of the feature flags that are on for this user and organization. For hiding UI only —
    /// each endpoint behind a flag enforces it on the server. See <c>FeatureClaims</c>.
    /// </summary>
    public string[] Features { get; set; } = Array.Empty<string>();

    /// <summary>"Light", "Dark" or "System".</summary>
    public string Theme { get; set; }

    /// <summary>Saved language, such as "uk-UA". Null when none is saved or it is no longer supported.</summary>
    public string? Language { get; set; }

    /// <summary>
    /// Whether this server pushes notifications over SignalR (<c>Notifications:RealTime</c>).
    /// When false the client must not connect to the hub and polls instead.
    /// </summary>
    public bool RealTimeNotifications { get; set; }
}
