// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Builds <see cref="IMailProvider"/> instances of one vendor type from configuration.
/// <para>
/// Each adapter project registers exactly one of these in DI through its own
/// <c>Add{Vendor}MailProvider</c> extension. <see cref="IMailProviderResolver"/> collects them all
/// and matches each configured entry's <c>Type</c> against <see cref="ProviderType"/>.
/// </para>
/// <para>
/// This indirection is what keeps this project free of vendor references: the resolver never names
/// a concrete provider, so adding Gmail or IMAP later means adding a project and a registration
/// call, with nothing here to change. Contrast <c>AiProviderRepository</c>, which switches over
/// vendor names directly and therefore has to reference every vendor's implementation.
/// </para>
/// </summary>
public interface IMailProviderFactory
{
    /// <summary>
    /// The <c>Type</c> value in configuration this factory answers to, e.g. <c>MicrosoftGraph</c>.
    /// Matched case-insensitively.
    /// </summary>
    string ProviderType { get; }

    /// <summary>
    /// Creates a provider for one configured entry. Throws when the entry is malformed in a way
    /// the factory cannot represent at all; for merely unusable configuration — a missing secret,
    /// say — return an instance reporting <see cref="IMailProvider.IsAvailable"/> false with a
    /// reason, so the UI can explain the problem rather than the provider vanishing.
    /// </summary>
    IMailProvider Create(MailProviderOptions options);

    /// <summary>
    /// Creates an instance usable <b>only</b> for <c>ParseNotifications</c> and
    /// <c>GetSubscriptionValidationResponse</c>, with no credentials attached.
    /// <para>
    /// The anonymous push endpoint must answer a provider's validation handshake and parse an
    /// incoming notification body before it can know which organization the notification belongs
    /// to — the subscription id is the only lookup key, and it is inside the body. Since provider
    /// configuration is now per-organization, there is no configured instance to reach for at that
    /// point. Both operations are credential-free, so this returns an instance that can perform
    /// them and nothing else.
    /// </para>
    /// <para>
    /// Every other member of the returned provider throws. Do not use this to reach any operation
    /// that talks to the vendor's API.
    /// </para>
    /// </summary>
    IMailProvider CreateForNotifications();
}
