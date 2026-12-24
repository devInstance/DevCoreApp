// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// What a calendar provider can actually do. Callers check before invoking rather than relying on
/// every adapter implementing every operation.
/// <para>
/// There is deliberately no <c>PushNotifications</c> flag: v1 calendar capture is poll-only. Graph
/// event subscriptions are a documented follow-up (see <c>docs/MailCalendarIntegrations.md</c>),
/// and adding the flag before the plumbing exists would let a caller believe push is available.
/// </para>
/// </summary>
[Flags]
public enum CalendarProviderCapabilities
{
    None = 0,

    /// <summary>Can query historical events by participant address — required for backfill.</summary>
    Search = 1 << 0,

    /// <summary>Supports watermark-based incremental sync — required for forward capture.</summary>
    IncrementalSync = 1 << 1
}
