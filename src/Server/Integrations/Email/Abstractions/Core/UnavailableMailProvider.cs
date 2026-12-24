// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Stands in for an entry that cannot be turned into a working provider — a factory that threw, an
/// unknown <c>Type</c>, or a secret that could not be decrypted. Keeps the key listed with an
/// explanation instead of silently dropping it, so the UI can tell an administrator what to fix.
/// <para>
/// Shared by the configuration-backed resolver and the per-organization one, which both need the
/// same "visible but unusable" behaviour.
/// </para>
/// </summary>
public sealed class UnavailableMailProvider : IMailProvider
{
    public UnavailableMailProvider(MailProviderOptions options, string reason)
        : this(options.Key, options.Type ?? string.Empty, options.DisplayName ?? options.Key, reason)
    {
    }

    public UnavailableMailProvider(string key, string providerType, string? displayName, string reason)
    {
        Key = key;
        ProviderType = providerType;
        DisplayName = displayName ?? key;
        UnavailableReason = reason;
    }

    public string Key { get; }

    public string ProviderType { get; }

    public string DisplayName { get; }

    public MailProviderCapabilities Capabilities => MailProviderCapabilities.None;

    public bool IsAvailable => false;

    public string? UnavailableReason { get; }

    private MailProviderException Fail()
        => new($"Mail provider '{Key}' is not usable: {UnavailableReason}");

    public Uri BuildAuthorizationUrl(MailAuthorizationRequest request) => throw Fail();

    public Task<MailTokenSet> ExchangeAuthorizationCodeAsync(string code, string redirectUri, string? codeVerifier = null, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<MailTokenSet> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<MailAccountInfo> GetAccountAsync(MailCredential credential, CancellationToken cancellationToken = default)
        => throw Fail();

    // Diagnostics must not throw — the caller is asking why this provider is broken, and
    // the answer is exactly what we already know.
    public Task<MailDiagnosticResult> CheckConnectivityAsync(MailCredential credential, CancellationToken cancellationToken = default)
        => Task.FromResult(MailDiagnosticResult.Failed(
            UnavailableReason ?? $"Mail provider '{Key}' is not usable.", TimeSpan.Zero));

    public Task<MailMessagePage> SearchAsync(MailCredential credential, MailSearchQuery query, string? pageCursor = null, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<MailMessage?> GetMessageAsync(MailCredential credential, string providerMessageId, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<MailSyncPage> ListSinceAsync(MailCredential credential, MailWatermark watermark, string? pageCursor = null, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<MailSendResult> SendAsync(MailCredential credential, MailOutgoingMessage message, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<MailSubscription> CreateSubscriptionAsync(MailCredential credential, MailSubscriptionRequest request, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task<MailSubscription> RenewSubscriptionAsync(MailCredential credential, string subscriptionId, DateTime? requestedExpiryUtc = null, CancellationToken cancellationToken = default)
        => throw Fail();

    public Task RemoveSubscriptionAsync(MailCredential credential, string subscriptionId, CancellationToken cancellationToken = default)
        => throw Fail();

    // Notification parsing must not throw even on an unusable provider — the endpoint is
    // unauthenticated, and an exception there would be a trivially triggerable error.
    public string? GetSubscriptionValidationResponse(IReadOnlyDictionary<string, string?> queryParameters) => null;

    public IReadOnlyList<MailNotification> ParseNotifications(string requestBody) => Array.Empty<MailNotification>();
}
