// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// What a provider can actually do. Callers check before invoking rather than relying on
/// every adapter implementing every operation — a provider that cannot do incremental sync
/// should say so, not silently fall back to a full crawl.
/// </summary>
[Flags]
public enum MailProviderCapabilities
{
    None = 0,

    /// <summary>Can query historical mail by participant address — required for backfill.</summary>
    Search = 1 << 0,

    /// <summary>Supports watermark-based incremental sync — required for forward capture.</summary>
    IncrementalSync = 1 << 1,

    /// <summary>Supports server-push subscriptions. Optional optimisation over polling.</summary>
    PushNotifications = 1 << 2,

    /// <summary>Refresh tokens can be revoked at the provider, not merely dropped locally.</summary>
    TokenRevocation = 1 << 3,

    /// <summary>
    /// Can send as the connected mailbox. Declared per provider; whether a given account may use it
    /// depends on the scopes that account granted, which the caller checks separately.
    /// </summary>
    Send = 1 << 4
}
