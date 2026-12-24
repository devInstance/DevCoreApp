// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Inputs for creating a push subscription.
/// </summary>
public sealed class MailSubscriptionRequest
{
    /// <summary>
    /// Publicly reachable HTTPS endpoint the provider will POST notifications to. Providers
    /// validate it with a challenge at creation time and refuse unreachable URLs.
    /// </summary>
    public required string NotificationUrl { get; init; }

    /// <summary>
    /// Secret echoed back on every notification so the receiver can verify it came from the
    /// provider on behalf of this subscription.
    /// <para>
    /// The receiving endpoint is necessarily unauthenticated, so this value is the only thing
    /// separating a real notification from a forged one. Generate it with
    /// <c>RandomNumberGenerator</c>, and compare it on receipt with
    /// <c>CryptographicOperations.FixedTimeEquals</c> — not <c>string.Equals</c>.
    /// </para>
    /// </summary>
    public required string ClientState { get; init; }

    /// <summary>
    /// Desired expiry, UTC. Providers clamp this to their own maximum, so always trust
    /// <see cref="MailSubscription.ExpiresAtUtc"/> on the result rather than assuming this was honoured.
    /// </summary>
    public DateTime? RequestedExpiryUtc { get; init; }
}
