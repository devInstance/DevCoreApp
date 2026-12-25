namespace DevInstance.DevCoreApp.Server.Services.Core.Background;

/// <summary>
/// Lets a background task act for the user who started it. Without it a task has no user and no permissions,
/// so services that check what the user may do refuse.
/// </summary>
public interface IBackgroundUserSession
{
    /// <summary>
    /// Loads the user's current profile, roles and permissions into this scope. The organizations are not
    /// changed: the task keeps those it was queued for.
    /// </summary>
    Task ActAsAsync(Guid userProfileId);
}
