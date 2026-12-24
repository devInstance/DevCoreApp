using DevInstance.LogScope;

namespace DevInstance.DevCoreApp.Client.Services.Core.Notifications;

/// <summary>
/// Keeps the signed-in user's unread-notification count current, whatever the hosting allows:
/// live over SignalR when the server offers it and the connection holds, otherwise by polling
/// <c>api/notifications/unread-count</c>. UI components only read <see cref="UnreadCount"/> and
/// listen to <see cref="Changed"/>.
/// </summary>
public interface IUnreadNotificationsMonitor : IAsyncDisposable
{
    int UnreadCount { get; }

    /// <summary>True while updates arrive live over SignalR; false while polling.</summary>
    bool IsLive { get; }

    event Action? Changed;

    /// <summary>
    /// Loads the count and starts keeping it current. <paramref name="realTime"/> is the server's
    /// <c>RealTimeNotifications</c> flag from <c>api/me</c>; false means never try the hub.
    /// Calling it again while running does nothing.
    /// </summary>
    Task StartAsync(bool realTime);

    /// <summary>Re-reads the count now (e.g. when the window regains focus). Skipped while live.</summary>
    Task RefreshAsync(bool force = false);

    /// <summary>Stops polling and disconnects the hub (sign-out).</summary>
    Task StopAsync();
}
