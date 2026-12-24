// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// An on-demand query against historical calendar events, used to backfill meetings with a
/// contact the consumer has only just started tracking.
/// <para>
/// Like the mail search, this is deliberately narrow: it always filters by participant. There is no
/// "give me the whole calendar" query — only events with a known contact are ever read.
/// </para>
/// </summary>
public sealed class CalendarSearchQuery
{
    /// <summary>
    /// Addresses of the contact(s) whose meetings we want. At least one is required; a query
    /// with an empty list must be rejected by the adapter rather than treated as "match everything".
    /// </summary>
    public required IReadOnlyList<string> ParticipantAddresses { get; init; }

    /// <summary>Lower bound on event start, UTC. Null means no lower bound.</summary>
    public DateTime? SinceUtc { get; init; }

    /// <summary>Upper bound on event start, UTC. Null means no upper bound.</summary>
    public DateTime? UntilUtc { get; init; }

    /// <summary>
    /// Events per page. Providers clamp this to their own maximum, so never assume a full page was
    /// returned — page until <see cref="CalendarEventPage.NextPageCursor"/> is null.
    /// </summary>
    public int PageSize { get; init; } = 50;

    /// <summary>
    /// Optional ceiling on events the caller intends to consume across all pages, so a contact with
    /// years of recurring standups cannot produce an unbounded backfill. Enforced by the caller while
    /// paging, not by the adapter.
    /// </summary>
    public int? MaxResults { get; init; } = 200;
}
