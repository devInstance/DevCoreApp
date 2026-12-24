// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// One page of an incremental sync.
/// <para>
/// Paging and the watermark are separate on purpose. <see cref="NextPageCursor"/> walks the
/// current run; <see cref="Watermark"/> is the durable resume point and only appears on the final
/// page. Collapsing them into one field lets a caller persist a mid-run position as if it were a
/// resume point, which silently skips the remaining pages on the next sync. A mid-run position
/// that is safe to persist is <see cref="Checkpoint"/>.
/// </para>
/// </summary>
public sealed class MailSyncPage
{
    public IReadOnlyList<MailMessage> Messages { get; init; } = Array.Empty<MailMessage>();

    /// <summary>
    /// Cursor for the next page of this run, or null when the run is complete. Opaque and
    /// provider-scoped. Not a watermark — do not persist it as one.
    /// </summary>
    public string? NextPageCursor { get; init; }

    /// <summary>
    /// The durable resume point, set only on the final page of a run; null while more pages
    /// remain.
    /// <para>
    /// Persist it only after this page's messages are committed. Storing it first means a crash
    /// mid-page skips those messages forever — the watermark says they were handled, so nothing
    /// will ever look at that range again.
    /// </para>
    /// </summary>
    public MailWatermark? Watermark { get; init; }

    /// <summary>
    /// A resume point for the middle of a run, set on every page that is not the last. Persist it
    /// (after this page's messages are committed) when a run may not reach its final page — a
    /// page budget, a crash, a throttle — and the next run continues from the next page instead of
    /// starting over. Unlike <see cref="NextPageCursor"/> it encodes the position as a watermark the
    /// adapter knows how to resume, so it does not skip the remaining pages.
    /// <para>
    /// Optional for adapters: one that leaves it null simply restarts an unfinished run.
    /// </para>
    /// </summary>
    public MailWatermark? Checkpoint { get; init; }

    /// <summary>
    /// True when the supplied watermark was rejected as expired or invalid. The caller falls back
    /// to a bounded timestamp window rather than a full re-crawl. Providers expire delta cursors
    /// after a period of inactivity, so this is an expected condition, not an error.
    /// </summary>
    public bool WatermarkExpired { get; init; }

    /// <summary>True when another page of this run is available.</summary>
    public bool HasMore => NextPageCursor is not null;
}
