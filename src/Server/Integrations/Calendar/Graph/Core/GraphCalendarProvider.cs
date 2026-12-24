// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// Microsoft 365 / Exchange Online adapter for <see cref="ICalendarProvider"/>, over Microsoft Graph.
/// <para>
/// Reading only — it reuses the mailbox's OAuth grant (with <c>Calendars.Read</c>) and never handles
/// tokens. It walks a single resource (the user's calendar via <c>calendarView</c>), so there is no
/// Inbox/Sent phase split like the mail adapter has.
/// </para>
/// </summary>
public sealed class GraphCalendarProvider : ICalendarProvider
{
    /// <summary>
    /// How far ahead the forward-sync delta window reaches. Generous so distant-but-real meetings are
    /// captured; the service layer caps what it actually stores (<c>CalendarSync:FutureHorizonDays</c>).
    /// </summary>
    internal static readonly TimeSpan ForwardHorizon = TimeSpan.FromDays(400);

    /// <summary>
    /// A small backward overlap on the forward window so a meeting that just occurred, or a
    /// clock-skewed recent change, is not missed. Real history comes from backfill, not this.
    /// </summary>
    internal static readonly TimeSpan BackwardOverlap = TimeSpan.FromDays(1);

    private readonly IGraphCalendarClient? client;

    /// <summary>Constructs a usable provider.</summary>
    internal GraphCalendarProvider(string key, string? displayName, IGraphCalendarClient client)
    {
        Key = key;
        DisplayName = displayName ?? "Microsoft 365";
        this.client = client;
    }

    /// <summary>Constructs an unusable provider that reports why. Keeps a misconfigured entry visible.</summary>
    internal GraphCalendarProvider(string key, string? displayName, string unavailableReason)
    {
        Key = key;
        DisplayName = displayName ?? "Microsoft 365";
        UnavailableReason = unavailableReason;
    }

    public string Key { get; }

    public string ProviderType => GraphCalendarSettings.ProviderTypeName;

    public string DisplayName { get; }

    public CalendarProviderCapabilities Capabilities =>
        CalendarProviderCapabilities.Search | CalendarProviderCapabilities.IncrementalSync;

    public bool IsAvailable => client is not null;

    public string? UnavailableReason { get; }

    public async Task<CalendarEventPage> SearchEventsAsync(
        CalendarCredential credential,
        CalendarSearchQuery query,
        string? pageCursor = null,
        CancellationToken cancellationToken = default)
    {
        if (query.ParticipantAddresses.Count == 0)
        {
            throw new CalendarProviderException(
                "A participant search requires at least one address. An unfiltered calendar query is not supported.");
        }

        // calendarView cannot filter by attendee server-side, so a window is read and matched here.
        // Only participant-matching events are returned — the same "read metadata to match, keep only
        // matches" ordering the mail adapter uses, so a personal calendar is never surfaced wholesale.
        var start = query.SinceUtc ?? DateTime.UtcNow.AddYears(-1);
        var end = query.UntilUtc ?? DateTime.UtcNow;

        var batch = await Client()
            .CalendarViewAsync(credential.AccessToken, start, end, Math.Max(1, query.PageSize), pageCursor, cancellationToken)
            .ConfigureAwait(false);

        var wanted = query.ParticipantAddresses
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Select(a => a.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);

        var matched = new List<CalendarEvent>();
        foreach (var graphEvent in batch.Events)
        {
            var mapped = GraphEventMapper.Map(graphEvent, Key);
            if (mapped is not null && Involves(mapped, wanted))
            {
                matched.Add(mapped);
            }
        }

        return new CalendarEventPage
        {
            Events = matched,
            NextPageCursor = batch.NextLink
        };
    }

    public async Task<CalendarEvent?> GetEventAsync(
        CalendarCredential credential,
        string providerEventId,
        CancellationToken cancellationToken = default)
    {
        var graphEvent = await Client()
            .GetEventAsync(credential.AccessToken, providerEventId, cancellationToken)
            .ConfigureAwait(false);

        return graphEvent is null ? null : GraphEventMapper.Map(graphEvent, Key);
    }

    public async Task<CalendarSyncPage> ListSinceAsync(
        CalendarCredential credential,
        CalendarWatermark watermark,
        string? pageCursor = null,
        CancellationToken cancellationToken = default)
    {
        GraphEventBatch batch;
        try
        {
            batch = await FetchAsync(credential, watermark, pageCursor, cancellationToken).ConfigureAwait(false);
        }
        catch (GraphCalendarSyncStateExpiredException)
        {
            // Not an error. The caller re-runs with a bounded window rather than a full re-crawl.
            return new CalendarSyncPage { WatermarkExpired = true };
        }

        var events = new List<CalendarEvent>(batch.Events.Count);
        var removed = new List<string>();
        foreach (var graphEvent in batch.Events)
        {
            // A deletion arrives as an "@removed" stub carrying only the id. Mapping it would fail on
            // the missing iCalUId and drop it silently — which is how deleted and rescheduled-away
            // meetings used to linger on deals.
            if (GraphEventMapper.IsRemoved(graphEvent))
            {
                if (!string.IsNullOrEmpty(graphEvent.Id))
                {
                    removed.Add(graphEvent.Id);
                }
                continue;
            }

            var mapped = GraphEventMapper.Map(graphEvent, Key);
            if (mapped is not null)
            {
                events.Add(mapped);
            }
        }

        // More pages in this run — carry the next link, not the watermark.
        if (!string.IsNullOrEmpty(batch.NextLink))
        {
            return new CalendarSyncPage { Events = events, RemovedEventIds = removed, NextPageCursor = batch.NextLink };
        }

        // Run complete: the delta link is the durable resume point. If Graph gave none (it always
        // should on a completed delta run), leave the watermark null so the next run re-seeds.
        var deltaLink = batch.DeltaLink;
        return new CalendarSyncPage
        {
            Events = events,
            RemovedEventIds = removed,
            Watermark = string.IsNullOrEmpty(deltaLink) ? null : CalendarWatermark.FromCursor(deltaLink)
        };
    }

    private Task<GraphEventBatch> FetchAsync(
        CalendarCredential credential,
        CalendarWatermark watermark,
        string? pageCursor,
        CancellationToken cancellationToken)
    {
        var graph = Client();

        if (!string.IsNullOrEmpty(pageCursor))
        {
            return graph.FollowDeltaLinkAsync(credential.AccessToken, pageCursor!, cancellationToken);
        }

        if (!string.IsNullOrEmpty(watermark.Cursor))
        {
            return graph.FollowDeltaLinkAsync(credential.AccessToken, watermark.Cursor!, cancellationToken);
        }

        // First sync, or recovery after an expired cursor. The lower bound is the recovery timestamp
        // when we have one, otherwise a small overlap before now.
        var now = DateTime.UtcNow;
        var start = watermark.SinceUtc ?? now.Subtract(BackwardOverlap);
        var end = now.Add(ForwardHorizon);
        return graph.SeedCalendarViewDeltaAsync(credential.AccessToken, start, end, cancellationToken);
    }

    private static bool Involves(CalendarEvent calendarEvent, HashSet<string> wanted)
    {
        foreach (var participant in calendarEvent.AllParticipants())
        {
            if (participant.Address is { Length: > 0 } address && wanted.Contains(address))
            {
                return true;
            }
        }

        return false;
    }

    private IGraphCalendarClient Client()
        => client ?? throw new CalendarProviderException(
            $"Calendar provider '{Key}' is not usable: {UnavailableReason}");
}
