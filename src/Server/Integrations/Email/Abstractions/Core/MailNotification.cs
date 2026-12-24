// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// One change reported by a provider push notification, normalized.
/// <para>
/// A notification is a <em>hint</em>, not data: it says something changed and roughly where. The
/// message itself is always fetched through the port afterwards, so a forged or malformed
/// notification can at worst cause a wasted lookup — never an injected interaction.
/// </para>
/// </summary>
public sealed class MailNotification
{
    /// <summary>The subscription this arrived for. Used to find the account it belongs to.</summary>
    public required string SubscriptionId { get; init; }

    /// <summary>
    /// The secret the provider echoes back, to be compared against the value stored when the
    /// subscription was created.
    /// <para>
    /// The receiving endpoint is necessarily unauthenticated, so this is the only thing separating
    /// a real notification from a forged one. Compare it with
    /// <c>CryptographicOperations.FixedTimeEquals</c>, never <c>string.Equals</c>.
    /// </para>
    /// </summary>
    public string? ClientState { get; init; }

    /// <summary>The provider's id for the changed message, if the notification names one.</summary>
    public string? ProviderMessageId { get; init; }

    /// <summary>Provider-specific change kind, e.g. <c>created</c> or <c>updated</c>.</summary>
    public string? ChangeType { get; init; }
}
