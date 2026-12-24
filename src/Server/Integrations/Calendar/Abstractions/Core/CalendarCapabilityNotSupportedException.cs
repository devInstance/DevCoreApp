// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// An operation was requested that this provider does not declare in
/// <see cref="ICalendarProvider.Capabilities"/>. A caller bug — check the capability first.
/// </summary>
public sealed class CalendarCapabilityNotSupportedException : CalendarProviderException
{
    public CalendarCapabilityNotSupportedException(string providerKey, CalendarProviderCapabilities capability)
        : base($"Calendar provider '{providerKey}' does not support {capability}.")
    {
        ProviderKey = providerKey;
        Capability = capability;
    }

    public string ProviderKey { get; }

    public CalendarProviderCapabilities Capability { get; }
}
