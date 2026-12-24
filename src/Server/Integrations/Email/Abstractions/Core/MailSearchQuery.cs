// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// An on-demand query against historical mail, used to backfill correspondence with a
/// contact the consumer has only just started tracking.
/// <para>
/// This is deliberately narrow: it always filters by participant. There is no "give me
/// everything" query, because the mailbox is never mirrored — only mail with a known
/// contact is ever read.
/// </para>
/// </summary>
public sealed class MailSearchQuery
{
    /// <summary>
    /// Addresses of the contact(s) whose correspondence we want. At least one is required;
    /// a query with an empty list must be rejected by the adapter rather than treated as
    /// "match everything".
    /// </summary>
    public required IReadOnlyList<string> ParticipantAddresses { get; init; }

    /// <summary>Lower bound on send time, UTC. Null means no lower bound.</summary>
    public DateTime? SinceUtc { get; init; }

    /// <summary>Upper bound on send time, UTC. Null means no upper bound.</summary>
    public DateTime? UntilUtc { get; init; }

    /// <summary>
    /// Messages per page. Providers clamp this to their own maximum, so never assume a full page
    /// was returned — page until <see cref="MailMessagePage.NextPageCursor"/> is null.
    /// </summary>
    public int PageSize { get; init; } = 50;

    /// <summary>
    /// Optional ceiling on messages the caller intends to consume across all pages, so a contact
    /// with years of history cannot produce an unbounded backfill. Enforced by the caller while
    /// paging, not by the adapter — the adapter has no idea how many pages will be requested.
    /// </summary>
    public int? MaxResults { get; init; } = 200;
}
