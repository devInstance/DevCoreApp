// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// A ready-to-use credential for reading a single mailbox's calendar. Callers obtain this by
/// resolving the mailbox's shared credential through the mail port's
/// <c>IMailAccountCredentialResolver</c> (which decrypts and refreshes as needed) and mapping its
/// access token across.
/// <para>
/// The two ports deliberately share no types — this mirrors <c>MailCredential</c> rather than
/// referencing it, exactly as <c>Mail*</c> and <c>Email*</c> stay separate. The mapping is a
/// one-liner in the service layer.
/// </para>
/// </summary>
public sealed class CalendarCredential
{
    public required string AccessToken { get; init; }

    /// <summary>
    /// The mailbox whose calendar this credential reads. Adapters acting on behalf of a mailbox
    /// other than the token's own subject use it; single-mailbox delegated providers may ignore it.
    /// </summary>
    public string? MailboxAddress { get; init; }
}
