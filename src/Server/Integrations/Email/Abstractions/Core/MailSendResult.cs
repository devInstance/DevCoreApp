// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>What <see cref="IMailProvider.SendAsync"/> knows about a message it has sent.</summary>
public sealed class MailSendResult
{
    /// <summary>
    /// The <c>Message-ID</c> the message went out under. The provider's value when
    /// <see cref="IsConfirmed"/>; otherwise the requested one, as a best guess.
    /// </summary>
    public required string InternetMessageId { get; init; }

    /// <summary>
    /// True when the provider's own copy of the sent message was found carrying the requested
    /// <c>Message-ID</c>.
    /// <para>
    /// False does <em>not</em> mean the send failed — it went out. It means the copy could not be
    /// found yet (Sent Items can lag by seconds), or the provider replaced the id. In the second case,
    /// recording under the requested id would not stop the inbound sync from recording the message
    /// a second time, so callers should log it.
    /// </para>
    /// </summary>
    public bool IsConfirmed { get; init; }

    /// <summary>The provider's id for the sent copy. Null unless <see cref="IsConfirmed"/>.</summary>
    public string? ProviderMessageId { get; init; }

    /// <summary>The provider's conversation id. Null unless <see cref="IsConfirmed"/>.</summary>
    public string? ThreadId { get; init; }

    /// <summary>Deep link to the sent copy. Null unless <see cref="IsConfirmed"/>.</summary>
    public string? WebLink { get; init; }

    /// <summary>When the message was sent, UTC — the provider's timestamp when confirmed, ours otherwise.</summary>
    public DateTime SentAtUtc { get; init; }
}
