// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// How far a mailbox has been synced. Providers differ in what they can offer, so this carries
/// either form:
/// <list type="bullet">
/// <item>an opaque provider <see cref="Cursor"/> (Microsoft Graph's delta link), which is exact
/// and reports deletions;</item>
/// <item>a <see cref="SinceUtc"/> timestamp, the fallback for providers with no cursor concept
/// and the recovery path when a cursor expires.</item>
/// </list>
/// <para>
/// Adapters prefer the cursor when both are set. Both null means "no sync has happened yet".
/// </para>
/// </summary>
public sealed class MailWatermark
{
    /// <summary>Opaque, provider-scoped cursor. Never parse or compare it across providers.</summary>
    public string? Cursor { get; init; }

    /// <summary>
    /// Timestamp floor, UTC. Used when <see cref="Cursor"/> is absent or was rejected as expired.
    /// <para>
    /// Providers order by server-side receipt, and clocks skew, so a sync starting exactly at the
    /// last-seen timestamp can miss messages that arrived in the same instant. Callers should
    /// overlap this backwards by a small margin and rely on Message-ID deduplication to absorb
    /// the repeats — re-reading a few messages is cheap, losing one is silent and permanent.
    /// </para>
    /// </summary>
    public DateTime? SinceUtc { get; init; }

    /// <summary>Nothing synced yet.</summary>
    public static MailWatermark None { get; } = new();

    public bool IsEmpty => Cursor is null && SinceUtc is null;

    public static MailWatermark FromCursor(string cursor) => new() { Cursor = cursor };

    public static MailWatermark FromTimestamp(DateTime sinceUtc) => new() { SinceUtc = sinceUtc };
}
