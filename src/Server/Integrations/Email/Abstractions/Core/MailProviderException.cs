// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Base for faults raised by a mail adapter. Adapters throw these rather than provider SDK
/// exception types, so no vendor type escapes the adapter — including on the failure path,
/// which is the easiest place for a leak to go unnoticed.
/// </summary>
public class MailProviderException : Exception
{
    public MailProviderException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
