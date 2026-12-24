// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// A send failed in a way that leaves it unknown whether the message went out — a server fault or
/// a dropped connection after the request was written.
/// <para>
/// Never retry on this: sending is not idempotent, and a retry can deliver the message twice. Tell
/// the user to check their Sent Items. If it did go out, the inbound sync records it from there.
/// </para>
/// </summary>
public sealed class MailSendOutcomeUnknownException : MailProviderException
{
    public MailSendOutcomeUnknownException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
