// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// Base for faults raised by a calendar adapter. Adapters throw these rather than provider SDK
/// exception types, so no vendor type escapes the adapter — including on the failure path.
/// </summary>
public class CalendarProviderException : Exception
{
    public CalendarProviderException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
