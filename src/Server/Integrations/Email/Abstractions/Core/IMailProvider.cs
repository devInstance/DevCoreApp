// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// The vendor-neutral port to a user's own mailbox. One implementation per vendor, each in its own project
/// under <c>src/Server/Integrations/Email/{Vendor}</c>, and each the only place that vendor's SDK
/// or wire format appears — including in exceptions and in date handling.
/// <para>
/// Implementations are constructed from configuration by <see cref="IMailProviderFactory"/> rather
/// than resolved from DI, because a provider is meaningless without its client id and secret.
/// They must be thread-safe: the resolver holds one instance per configured key for the process
/// lifetime.
/// </para>
/// <para>
/// The port covers the OAuth dance, reading, and sending as the connected mailbox, because all
/// three are vendor-specific and ride the same credential — splitting them would mean several
/// registries keyed the same way for no benefit. Sending here is the <em>user's</em> mail, from their
/// own mailbox, on an explicit action. It is unrelated to <c>IEmailProvider</c> in
/// <c>src/Server/Email/Processor</c> (<c>EmailProcessor</c>), which sends the application's own mail
/// (notifications, password resets) through SMTP/SendGrid, with its own lifecycle, providers and
/// configuration. The two share no types, which is why the model here is named <c>Mail*</c> rather
/// than <c>Email*</c>: <c>EmailAddress</c> and <c>IEmailMessage</c> already exist in that namespace,
/// and <c>Server.Services</c> references both.
/// </para>
/// </summary>
public interface IMailProvider
{
    /// <summary>
    /// Stable identifier from configuration, stored on every connected account. Distinct from
    /// <see cref="ProviderType"/> so the same vendor can be configured twice — for example two
    /// Entra app registrations serving different customer tenants — under different keys.
    /// </summary>
    string Key { get; }

    /// <summary>Which implementation backs this entry, e.g. <c>MicrosoftGraph</c>.</summary>
    string ProviderType { get; }

    string DisplayName { get; }

    /// <summary>
    /// What this provider can do. <see cref="MailProviderCapabilities.IncrementalSync"/> is
    /// mandatory — <see cref="ListSinceAsync"/> is the forward-sync contract every provider must
    /// honour. Everything else is optional and must be checked before use.
    /// </summary>
    MailProviderCapabilities Capabilities { get; }

    /// <summary>
    /// False when the entry is configured but unusable — missing client secret, say. The
    /// provider stays listed rather than being dropped, so the UI can explain why it cannot be
    /// connected instead of silently offering nothing.
    /// </summary>
    bool IsAvailable { get; }

    /// <summary>Why <see cref="IsAvailable"/> is false. Null when it is true.</summary>
    string? UnavailableReason { get; }

    // ---- Authorization ----------------------------------------------------------------------

    /// <summary>Builds the provider's consent URL to redirect the user to.</summary>
    Uri BuildAuthorizationUrl(MailAuthorizationRequest request);

    /// <summary>
    /// Exchanges the callback's authorization code for tokens.
    /// </summary>
    /// <param name="codeVerifier">
    /// The PKCE verifier matching the <see cref="MailAuthorizationRequest.CodeChallenge"/> sent when
    /// the consent URL was built. Must be supplied whenever a challenge was, and omitted when it
    /// was not — a provider that received a challenge will reject a redemption without the verifier.
    /// </param>
    Task<MailTokenSet> ExchangeAuthorizationCodeAsync(
        string code,
        string redirectUri,
        string? codeVerifier = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Exchanges a refresh token for a fresh access token.
    /// </summary>
    /// <exception cref="MailAuthorizationRequiredException">
    /// The refresh token is no longer valid and the user must consent again.
    /// </exception>
    Task<MailTokenSet> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the credential at the provider. Only meaningful when
    /// <see cref="MailProviderCapabilities.TokenRevocation"/> is present; otherwise a no-op, and
    /// the caller still discards its stored copy.
    /// </summary>
    Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reports which mailbox a credential actually belongs to.
    /// <para>
    /// Required to compute direction: a message is outgoing when its sender is this address.
    /// Read once at connect time and stored on the account, rather than trusting whatever the
    /// user typed — the consent screen lets them pick a different mailbox than the one hinted.
    /// </para>
    /// </summary>
    Task<MailAccountInfo> GetAccountAsync(
        MailCredential credential,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies that a credential can actually reach its mailbox — a real round trip, not a
    /// token-expiry check.
    /// <para>
    /// Never throws: transport faults, expired consent and provider outages all come back as a
    /// failed <see cref="MailDiagnosticResult"/>. Used by the account UI and by the sync loop
    /// before deciding an account is broken.
    /// </para>
    /// </summary>
    Task<MailDiagnosticResult> CheckConnectivityAsync(
        MailCredential credential,
        CancellationToken cancellationToken = default);

    // ---- Reading ----------------------------------------------------------------------------

    /// <summary>
    /// Searches historical mail involving the given participants, newest first. This is the
    /// backfill path — reaching correspondence that predates the consumer's own record.
    /// <para>
    /// Requires <see cref="MailProviderCapabilities.Search"/>. Pass
    /// <see cref="MailMessagePage.NextPageCursor"/> back as <paramref name="pageCursor"/> to
    /// continue; pass null to start.
    /// </para>
    /// <para>
    /// Returned messages carry <see cref="MailMessage.BodyPreview"/> but not
    /// <see cref="MailMessage.BodyText"/> — see <see cref="GetMessageAsync"/>.
    /// </para>
    /// </summary>
    Task<MailMessagePage> SearchAsync(
        MailCredential credential,
        MailSearchQuery query,
        string? pageCursor = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches one message in full, including <see cref="MailMessage.BodyText"/>.
    /// <para>
    /// Called only for messages already matched to a known contact, so full bodies are fetched for
    /// the small subset actually being stored rather than for everything in the mailbox.
    /// </para>
    /// </summary>
    /// <returns>Null when the message no longer exists — it may have been deleted since it was listed.</returns>
    Task<MailMessage?> GetMessageAsync(
        MailCredential credential,
        string providerMessageId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists messages sent or received since <paramref name="watermark"/>. This is the mandatory
    /// forward-sync contract — every provider implements it, and polling it must always work even
    /// where <see cref="MailProviderCapabilities.PushNotifications"/> is absent.
    /// <para>
    /// Pass <see cref="MailWatermark.None"/> for a first sync: that establishes a resume point
    /// <em>without</em> returning history. History is backfill's job. Conflating the two would
    /// re-crawl an entire mailbox the moment it is connected.
    /// </para>
    /// <para>
    /// Page with <paramref name="pageCursor"/>; persist <see cref="MailSyncPage.Watermark"/> only
    /// when it is non-null, and only after the page's messages are committed.
    /// </para>
    /// </summary>
    Task<MailSyncPage> ListSinceAsync(
        MailCredential credential,
        MailWatermark watermark,
        string? pageCursor = null,
        CancellationToken cancellationToken = default);

    // ---- Sending (optional) -----------------------------------------------------------------

    /// <summary>
    /// Sends a message as the mailbox the credential belongs to, keeping a copy in its Sent Items.
    /// <para>
    /// Requires <see cref="MailProviderCapabilities.Send"/>, and a credential whose consent includes
    /// the provider's send scope. Never retried on anything but throttling — sending is not
    /// idempotent, and a retried server fault can deliver the message twice.
    /// </para>
    /// </summary>
    /// <exception cref="MailCapabilityNotSupportedException">The provider cannot send.</exception>
    /// <exception cref="MailAuthorizationRequiredException">
    /// The credential is invalid or was not granted the send scope; the user must reconnect.
    /// </exception>
    /// <exception cref="MailSendOutcomeUnknownException">
    /// The send may or may not have gone out. Do not retry.
    /// </exception>
    Task<MailSendResult> SendAsync(
        MailCredential credential,
        MailOutgoingMessage message,
        CancellationToken cancellationToken = default);

    // ---- Push notifications (optional) ------------------------------------------------------

    /// <summary>
    /// Creates a push subscription on the mailbox. Optional optimisation over polling.
    /// </summary>
    /// <exception cref="MailCapabilityNotSupportedException">
    /// This provider does not declare <see cref="MailProviderCapabilities.PushNotifications"/>.
    /// </exception>
    Task<MailSubscription> CreateSubscriptionAsync(
        MailCredential credential,
        MailSubscriptionRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Extends an existing subscription. Providers cap lifetimes at a few days, so anything
    /// relying on push must renew on a schedule.
    /// </summary>
    /// <exception cref="MailCapabilityNotSupportedException">
    /// This provider does not declare <see cref="MailProviderCapabilities.PushNotifications"/>.
    /// </exception>
    Task<MailSubscription> RenewSubscriptionAsync(
        MailCredential credential,
        string subscriptionId,
        DateTime? requestedExpiryUtc = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Answers a provider's subscription-validation handshake.
    /// <para>
    /// Returns the body to echo back when <paramref name="queryParameters"/> represent a validation
    /// request, or null when this is an ordinary notification. Providers impose a short deadline on
    /// this (Graph: 10 seconds), so implementations must not do any I/O.
    /// </para>
    /// </summary>
    string? GetSubscriptionValidationResponse(IReadOnlyDictionary<string, string?> queryParameters);

    /// <summary>
    /// Parses a push notification payload into normalized notifications.
    /// <para>
    /// Must never throw. The endpoint receiving these is unauthenticated and reachable by anyone,
    /// so malformed or hostile input is expected traffic — return an empty list instead.
    /// </para>
    /// </summary>
    IReadOnlyList<MailNotification> ParseNotifications(string requestBody);

    /// <summary>
    /// Removes a subscription. Must tolerate an already-expired or already-deleted subscription
    /// without throwing — this runs on the disconnect path, where failing to clean up would leave
    /// the account undeletable.
    /// </summary>
    /// <exception cref="MailCapabilityNotSupportedException">
    /// This provider does not declare <see cref="MailProviderCapabilities.PushNotifications"/>.
    /// </exception>
    Task RemoveSubscriptionAsync(
        MailCredential credential,
        string subscriptionId,
        CancellationToken cancellationToken = default);
}
