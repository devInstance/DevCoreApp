// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// A live push-notification subscription on a mailbox.
/// <para>
/// Push is strictly an optimisation. Every provider must support watermark polling, so a caller
/// that never creates a subscription still captures all mail — just with more latency.
/// </para>
/// </summary>
public sealed class MailSubscription
{
    /// <summary>The provider's subscription identifier, opaque and provider-scoped.</summary>
    public required string SubscriptionId { get; init; }

    /// <summary>
    /// When the provider will stop sending notifications, UTC. Providers cap subscription
    /// lifetimes at a few days, so anything relying on push must renew well before this.
    /// </summary>
    public DateTime ExpiresAtUtc { get; init; }
}
