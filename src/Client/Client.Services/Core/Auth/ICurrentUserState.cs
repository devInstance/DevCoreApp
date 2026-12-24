using System.Security.Claims;
using DevInstance.DevCoreApp.Client.Services.Core.Me;
using DevInstance.DevCoreApp.Client.Services.Core.Time;
using DevInstance.DevCoreApp.Shared.Model.Core.FeatureFlags;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;
using Microsoft.AspNetCore.Components.Authorization;

namespace DevInstance.DevCoreApp.Client.Services.Core.Auth;

/// <summary>The signed-in user as the UI sees them (from <c>GET api/me</c>).</summary>
public interface ICurrentUserState
{
    /// <summary>Null when signed out or not loaded yet.</summary>
    CurrentUserItem? User { get; }

    /// <summary>Re-reads <c>api/me</c>, e.g. after the user edits their profile.</summary>
    void Reload();
}
