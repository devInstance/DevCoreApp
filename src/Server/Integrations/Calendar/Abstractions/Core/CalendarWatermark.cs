// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// How far a calendar has been synced. Carries either an opaque provider <see cref="Cursor"/>
/// (Microsoft Graph's events delta link) or a <see cref="SinceUtc"/> timestamp fallback, mirroring
/// the mail port's watermark. Adapters prefer the cursor when both are set; both null means no sync
/// has happened yet.
/// </summary>
public sealed class CalendarWatermark
{
    /// <summary>Opaque, provider-scoped cursor. Never parse or compare it across providers.</summary>
    public string? Cursor { get; init; }

    /// <summary>
    /// Timestamp floor, UTC. Used when <see cref="Cursor"/> is absent or was rejected as expired.
    /// Overlap it backwards a little and lean on <c>(owner, ICalUid, StartUtc)</c> deduplication to
    /// absorb the repeats — re-reading a few events is cheap, losing one is silent.
    /// </summary>
    public DateTime? SinceUtc { get; init; }

    /// <summary>Nothing synced yet.</summary>
    public static CalendarWatermark None { get; } = new();

    public bool IsEmpty => Cursor is null && SinceUtc is null;

    public static CalendarWatermark FromCursor(string cursor) => new() { Cursor = cursor };

    public static CalendarWatermark FromTimestamp(DateTime sinceUtc) => new() { SinceUtc = sinceUtc };
}
