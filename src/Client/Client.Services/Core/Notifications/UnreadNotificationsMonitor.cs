using DevInstance.LogScope;

namespace DevInstance.DevCoreApp.Client.Services.Core.Notifications;

public sealed class UnreadNotificationsMonitor : IUnreadNotificationsMonitor
{
    private readonly INotificationService notifications;
    private readonly INotificationHubClient hub;
    private readonly IScopeLog log;
    private CancellationTokenSource? polling;
    private bool hubStarting;

    public UnreadNotificationsMonitor(INotificationService notifications, INotificationHubClient hub, IScopeManager logManager)
    {
        this.notifications = notifications;
        this.hub = hub;
        log = logManager.CreateLogger(this);
    }

    /// <summary>How often to re-read the count while not live.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(60);

    public int UnreadCount { get; private set; }

    public bool IsLive => hub.IsConnected;

    public event Action? Changed;

    public async Task StartAsync(bool realTime)
    {
        if (polling != null)
        {
            return;
        }

        using var l = log.TraceScope();
        polling = new CancellationTokenSource();

        await RefreshAsync(force: true);

        if (realTime)
        {
            hub.OnUnreadCountUpdated += OnPushed;
            hub.OnConnectionChanged += OnConnectionChanged;
            // The hub reports its first connect through OnConnectionChanged too; the count was
            // just loaded, so only later (re)connects trigger a re-sync.
            hubStarting = true;
            try
            {
                await hub.StartAsync();
            }
            catch (Exception ex)
            {
                // WebSockets, SSE and long polling all failed (host cannot hold connections).
                l.W($"Notification hub unavailable, polling instead: {ex.Message}");
            }
            finally
            {
                hubStarting = false;
            }
        }

        _ = PollAsync(polling.Token);
    }

    public async Task RefreshAsync(bool force = false)
    {
        if (!force && IsLive)
        {
            return;
        }

        var result = await notifications.GetUnreadCountAsync();
        if (result.Success)
        {
            Set(result.Result);
        }
    }

    public async Task StopAsync()
    {
        if (polling == null)
        {
            return;
        }

        polling.Cancel();
        polling.Dispose();
        polling = null;

        hub.OnUnreadCountUpdated -= OnPushed;
        hub.OnConnectionChanged -= OnConnectionChanged;
        await hub.StopAsync();
        Set(0);
    }

    private async Task PollAsync(CancellationToken cancellation)
    {
        try
        {
            using var timer = new PeriodicTimer(PollInterval);
            while (await timer.WaitForNextTickAsync(cancellation))
            {
                await RefreshAsync();
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped.
        }
    }

    private void OnPushed(int count) => Set(count);

    // A push sent while the connection was down is lost; re-sync once it is back.
    private void OnConnectionChanged(Exception? error)
    {
        if (error == null && !hubStarting)
        {
            _ = RefreshAsync(force: true);
        }
        Changed?.Invoke();
    }

    private void Set(int count)
    {
        if (count != UnreadCount)
        {
            UnreadCount = count;
            Changed?.Invoke();
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());
}
