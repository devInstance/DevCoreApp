// Copyright (c) DevInstance LLC. All rights reserved.

using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// The seam between <see cref="GraphCalendarProvider"/> and the Graph SDK.
/// <para>
/// Internal, and it still speaks Graph types — fine, because it never escapes this assembly. Its
/// purpose is to let the provider's orchestration (paging, cursor bookkeeping, participant
/// filtering) be tested without an HTTP stack or a Kiota request pipeline.
/// </para>
/// </summary>
internal interface IGraphCalendarClient
{
    /// <summary>
    /// Reads a bounded window of the calendar via <c>/me/calendarView</c>, which expands recurring
    /// series into individual occurrences. Used for backfill. <paramref name="nextLink"/> continues a
    /// previous response; null starts fresh. Bodies are excluded.
    /// </summary>
    Task<GraphEventBatch> CalendarViewAsync(
        string accessToken,
        DateTime startUtc,
        DateTime endUtc,
        int pageSize,
        string? nextLink,
        CancellationToken cancellationToken);

    /// <summary>Fetches one event including its body.</summary>
    Task<GraphModels.Event?> GetEventAsync(
        string accessToken,
        string eventId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Establishes a <c>/me/calendarView/delta</c> cursor over the forward window, returning the
    /// current events in that window (near-future meetings) and a delta link to resume from. Past
    /// history is backfill's job, so the window's lower bound is near "now".
    /// </summary>
    Task<GraphEventBatch> SeedCalendarViewDeltaAsync(
        string accessToken,
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken);

    /// <summary>Continues a delta next-link or replays a delta link produced by a previous call.</summary>
    Task<GraphEventBatch> FollowDeltaLinkAsync(
        string accessToken,
        string link,
        CancellationToken cancellationToken);

    /// <summary>Continues a plain <c>calendarView</c> next-link (backfill paging).</summary>
    Task<GraphEventBatch> FollowViewLinkAsync(
        string accessToken,
        string link,
        CancellationToken cancellationToken);
}
