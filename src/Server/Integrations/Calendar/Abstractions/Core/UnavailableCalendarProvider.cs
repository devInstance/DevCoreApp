// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// Stands in for an entry that cannot be turned into a working provider — a factory that threw, or
/// an unknown <c>Type</c>. Keeps the key listed with an explanation instead of silently dropping it.
/// </summary>
public sealed class UnavailableCalendarProvider : ICalendarProvider
{
    public UnavailableCalendarProvider(CalendarProviderOptions options, string reason)
        : this(options.Key, options.Type ?? string.Empty, options.DisplayName ?? options.Key, reason)
    {
    }

    public UnavailableCalendarProvider(string key, string providerType, string? displayName, string reason)
    {
        Key = key;
        ProviderType = providerType;
        DisplayName = displayName ?? key;
        UnavailableReason = reason;
    }

    public string Key { get; }

    public string ProviderType { get; }

    public string DisplayName { get; }

    public CalendarProviderCapabilities Capabilities => CalendarProviderCapabilities.None;

    public bool IsAvailable => false;

    public string? UnavailableReason { get; }

    private CalendarProviderException Fail()
        => new($"Calendar provider '{Key}' is not usable: {UnavailableReason}");

    public Task<CalendarEventPage> SearchEventsAsync(CalendarCredential credential, CalendarSearchQuery query, string? pageCursor = null, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<CalendarEvent?> GetEventAsync(CalendarCredential credential, string providerEventId, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<CalendarSyncPage> ListSinceAsync(CalendarCredential credential, CalendarWatermark watermark, string? pageCursor = null, CancellationToken cancellationToken = default)
        => throw Fail();
}
