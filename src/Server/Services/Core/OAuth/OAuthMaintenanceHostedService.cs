using System;
using System.Threading;
using System.Threading.Tasks;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// Daily cleanup of the MCP authorization server's tables (docs/mcp-oauth-plan.md §4.7). Open
/// registration (D2) lets anyone add rows to <c>OAuthClients</c>, and every authorize call and refresh
/// adds rows of its own; without this they grow without bound.
///
/// <list type="bullet">
/// <item>Authorization requests whose request and code both expired more than a day ago.</item>
/// <item>Tokens that expired more than a day ago (a spent refresh token is useless once expired, so
/// reuse detection loses nothing).</item>
/// <item>Clients that never obtained a token within a day of registering, and clients unused for longer
/// than a refresh token lives that have no live grant (deleting one cascades to its revoked grants).</item>
/// </list>
///
/// Runs in-process on its own timer rather than through <c>IBackgroundWorker</c>: these tables belong to
/// no organization, and a background task row must name one (its <c>OrganizationId</c> is a foreign key).
/// The deletes are single <c>ExecuteDelete</c> statements that ignore the organization filter on purpose.
/// Registered by the host only while <c>Mcp:OAuth:Enabled</c>.
/// </summary>
public sealed class OAuthMaintenanceHostedService : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <summary>First run shortly after startup, not during it.</summary>
    public static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(5);

    /// <summary>Expired rows are kept this long, so a failure just past expiry can still be looked into.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory scopeFactory;
    private readonly OAuthServerSettings settings;
    private readonly IScopeLog log;

    public OAuthMaintenanceHostedService(IServiceScopeFactory scopeFactory, IOptions<OAuthServerSettings> settings, IScopeManager logManager)
    {
        this.scopeFactory = scopeFactory;
        this.settings = settings.Value;
        log = logManager.CreateLogger(this);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepAsync();
            }
            catch (Exception ex)
            {
                // Must survive a failed sweep, or cleanup stops until the host restarts.
                log.E($"OAuth cleanup failed: {ex.Message}");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task SweepAsync()
    {
        using var l = log.TraceScope();
        using var scope = scopeFactory.CreateScope();
        var time = scope.ServiceProvider.GetRequiredService<ITimeProvider>();
        await using var repo = scope.ServiceProvider.GetRequiredService<IQueryRepositoryFactory>().CreateSystem();

        var now = time.CurrentTime;
        var cutoff = now - Retention;
        var requests = await repo.GetOAuthAuthorizationRequestQuery(null!).DeleteExpiredAsync(cutoff);
        var tokens = await repo.GetOAuthTokenQuery(null!).DeleteExpiredAsync(cutoff);
        var clients = await repo.GetOAuthClientQuery(null!).DeleteAbandonedAsync(
            createdBefore: cutoff,
            lastUsedBefore: now - settings.RefreshTokenLifetime - Retention);

        l.I($"OAuth cleanup removed {requests} authorization request(s), {tokens} token(s), {clients} client(s).");
    }
}
