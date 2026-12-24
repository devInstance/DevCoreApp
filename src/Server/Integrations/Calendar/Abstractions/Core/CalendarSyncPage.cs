// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// One page of an incremental sync.
/// <para>
/// Paging and the watermark are separate on purpose. <see cref="NextPageCursor"/> walks the current
/// run; <see cref="Watermark"/> is the durable resume point and only appears on the final page.
/// Collapsing them lets a caller persist a mid-run position as a resume point, silently skipping the
/// remaining pages on the next sync.
/// </para>
/// </summary>
public sealed class CalendarSyncPage
{
    public IReadOnlyList<CalendarEvent> Events { get; init; } = Array.Empty<CalendarEvent>();

    /// <summary>
    /// Provider event ids (<see cref="CalendarEvent.ProviderEventId"/>) the provider reports as gone
    /// from this mailbox's calendar since the watermark. A removal carries nothing but the id — no
    /// <c>iCalUId</c>, no times — and "gone" is broader than deleted: an event moved outside the
    /// sync window is reported the same way. Consumers should re-fetch with
    /// <see cref="ICalendarProvider.GetEventAsync"/> before acting: null means it really is gone.
    /// </summary>
    public IReadOnlyList<string> RemovedEventIds { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Cursor for the next page of this run, or null when the run is complete. Opaque and
    /// provider-scoped. Not a watermark — do not persist it as one.
    /// </summary>
    public string? NextPageCursor { get; init; }

    /// <summary>
    /// The durable resume point, set only on the final page of a run; null while more pages remain.
    /// Persist it only after this page's events are committed.
    /// </summary>
    public CalendarWatermark? Watermark { get; init; }

    /// <summary>
    /// True when the supplied watermark was rejected as expired or invalid. The caller falls back to
    /// a bounded timestamp window rather than a full re-crawl. Delta cursors expire after a period of
    /// inactivity, so this is expected, not an error.
    /// </summary>
    public bool WatermarkExpired { get; init; }

    /// <summary>True when another page of this run is available.</summary>
    public bool HasMore => NextPageCursor is not null;
}
