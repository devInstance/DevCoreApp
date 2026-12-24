// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// The credential is no longer usable and the mailbox owner must consent again — token revoked,
/// expired, or the <c>Calendars.Read</c> scope withdrawn (or never granted, on a mailbox connected
/// before calendar support existed). Retrying cannot fix it: flag the account and prompt a reconnect.
/// </summary>
public sealed class CalendarAuthorizationRequiredException : CalendarProviderException
{
    public CalendarAuthorizationRequiredException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
