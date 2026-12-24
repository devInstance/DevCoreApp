// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// A mail message normalized away from any provider's wire format.
/// <para>
/// All <see cref="DateTime"/> values are UTC with <c>Kind = Utc</c>. Adapters are responsible
/// for converting provider timestamps; nothing downstream re-interprets them.
/// </para>
/// </summary>
public sealed class MailMessage
{
    /// <summary>
    /// The configured provider key this message came from. Carried on the message so a caller
    /// holding a mixed batch can tell which provider each one belongs to — and, critically, so
    /// <see cref="ThreadId"/> is never compared across providers by accident.
    /// </summary>
    public required string ProviderKey { get; init; }

    /// <summary>
    /// The RFC 5322 <c>Message-ID</c> header. This is the only identifier that is stable
    /// across providers and across mailboxes, and it is the deduplication key — the same
    /// message sitting in two reps' mailboxes carries the same value here.
    /// Never deduplicate on <see cref="ProviderMessageId"/>.
    /// </summary>
    public required string InternetMessageId { get; init; }

    /// <summary>
    /// The provider's own message identifier. Opaque, provider-scoped, and only useful for
    /// fetching this message again from the same provider and mailbox.
    /// </summary>
    public string? ProviderMessageId { get; init; }

    /// <summary>
    /// The provider's conversation/thread identifier. Opaque and provider-scoped: it is safe
    /// to group interactions by it for display, but never compare it across providers.
    /// </summary>
    public string? ThreadId { get; init; }

    public string? Subject { get; init; }

    /// <summary>
    /// A short plain-text preview, typically the first couple of hundred characters.
    /// <para>
    /// Populated by list, search and sync operations, which return it cheaply. Enough to decide
    /// whether a message is worth keeping without paying for the full body of every message in
    /// the mailbox.
    /// </para>
    /// </summary>
    public string? BodyPreview { get; init; }

    /// <summary>
    /// The full plain-text body. Adapters convert HTML bodies to text so consumers can store,
    /// search and summarise it without an HTML parser.
    /// <para>
    /// Null on messages returned by list, search and sync: providers do not include full bodies
    /// in collection responses, and fetching them for every message would make each sync page
    /// enormous. Call <see cref="IMailProvider.GetMessageAsync"/> for a message worth storing.
    /// </para>
    /// </summary>
    public string? BodyText { get; init; }

    public MailAddress? From { get; init; }

    public IReadOnlyList<MailAddress> To { get; init; } = Array.Empty<MailAddress>();

    public IReadOnlyList<MailAddress> Cc { get; init; } = Array.Empty<MailAddress>();

    /// <summary>When the message was sent, UTC.</summary>
    public DateTime SentAtUtc { get; init; }

    /// <summary>When the mailbox received it, UTC. Equals <see cref="SentAtUtc"/> for sent mail.</summary>
    public DateTime ReceivedAtUtc { get; init; }

    public bool HasAttachments { get; init; }

    /// <summary>
    /// Deep link that opens this message in the provider's web client, when the provider supplies
    /// one. Lets a consumer link from its own record to the real thread.
    /// <para>
    /// Opening it requires a session with the provider, and it is only meaningful to someone with
    /// access to that mailbox — treat it as a convenience, not as a way to expose message content
    /// to users who could not otherwise see it.
    /// </para>
    /// </summary>
    public string? WebLink { get; init; }

    /// <summary>
    /// Every participant on the message — From, To and Cc combined. Used to find the
    /// counterparty by eliminating internal addresses.
    /// </summary>
    public IEnumerable<MailAddress> AllParticipants()
    {
        if (From is not null)
        {
            yield return From;
        }

        foreach (var address in To)
        {
            yield return address;
        }

        foreach (var address in Cc)
        {
            yield return address;
        }
    }
}
