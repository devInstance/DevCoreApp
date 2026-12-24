// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// One page of messages from a search.
/// </summary>
public sealed class MailMessagePage
{
    public IReadOnlyList<MailMessage> Messages { get; init; } = Array.Empty<MailMessage>();

    /// <summary>
    /// Cursor for the next page, or null when this is the last one. Opaque and provider-scoped:
    /// pass it back unmodified, and never persist it as a watermark — a page cursor describes a
    /// position inside one result set, not a point in the mailbox's history.
    /// </summary>
    public string? NextPageCursor { get; init; }

    /// <summary>True when another page is available.</summary>
    public bool HasMore => NextPageCursor is not null;
}
