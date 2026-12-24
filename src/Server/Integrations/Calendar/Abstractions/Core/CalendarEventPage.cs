// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>One page of events from a search.</summary>
public sealed class CalendarEventPage
{
    public IReadOnlyList<CalendarEvent> Events { get; init; } = Array.Empty<CalendarEvent>();

    /// <summary>
    /// Cursor for the next page, or null when this is the last one. Opaque and provider-scoped:
    /// pass it back unmodified, and never persist it as a watermark.
    /// </summary>
    public string? NextPageCursor { get; init; }

    /// <summary>True when another page is available.</summary>
    public bool HasMore => NextPageCursor is not null;
}
