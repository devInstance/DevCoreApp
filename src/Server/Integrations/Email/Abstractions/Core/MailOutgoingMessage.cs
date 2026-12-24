// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// A message to send as the connected mailbox, through <see cref="IMailProvider.SendAsync"/>.
/// <para>
/// There is no <c>From</c>: a provider sends as the mailbox the credential belongs to, and nothing
/// else. Sending on behalf of another address is a different permission the port does not ask for.
/// </para>
/// </summary>
public sealed class MailOutgoingMessage
{
    public required IReadOnlyList<MailAddress> To { get; init; }

    public IReadOnlyList<MailAddress> Cc { get; init; } = Array.Empty<MailAddress>();

    public required string Subject { get; init; }

    /// <summary>
    /// Plain text. Sent as-is when <see cref="BodyHtml"/> is absent — the provider adds no signature.
    /// When <see cref="BodyHtml"/> is set this is not sent; it stays the readable form the caller
    /// records, so history and search never have to read markup.
    /// </summary>
    public required string BodyText { get; init; }

    /// <summary>
    /// An HTML body. When set, the provider sends this instead of <see cref="BodyText"/>, as HTML.
    /// Sent as-is: the caller owns the markup, including encoding any values it substituted into it.
    /// </summary>
    public string? BodyHtml { get; init; }

    /// <summary>
    /// The RFC 5322 <c>Message-ID</c> to send under, angle brackets included, chosen by the caller.
    /// <para>
    /// Chosen up front rather than read back afterwards so the caller can record the message under
    /// the same deduplication key the inbound sync will later see in Sent Items — without it, every
    /// message sent from the app would be recorded twice. Use <see cref="NewInternetMessageId"/>.
    /// Whether the provider actually kept it is reported in <see cref="MailSendResult.IsConfirmed"/>.
    /// </para>
    /// </summary>
    public required string InternetMessageId { get; init; }

    /// <summary>
    /// The <c>Message-ID</c> this replies to, for threading. Reserved: adapters ignore it until
    /// reply threading is implemented.
    /// </summary>
    public string? InReplyToInternetMessageId { get; init; }

    /// <summary>
    /// A fresh, globally unique <c>Message-ID</c>, with the sender's domain on the right-hand side as
    /// RFC 5322 recommends. A random value, not a database id — it is a mail header, never a key the
    /// application issues to a client.
    /// </summary>
    public static string NewInternetMessageId(string senderAddress)
    {
        var at = senderAddress.LastIndexOf('@');
        var domain = at >= 0 && at < senderAddress.Length - 1
            ? senderAddress[(at + 1)..].Trim().ToLowerInvariant()
            : "localhost";

        return $"<{Guid.NewGuid():N}@{domain}>";
    }
}
