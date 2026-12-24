// Copyright (c) DevInstance LLC. All rights reserved.

using System.Diagnostics;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Microsoft 365 / Exchange Online adapter for <see cref="IMailProvider"/>, over Microsoft Graph.
/// <para>
/// Uses <em>delegated</em> permissions: each user consents to their own mailbox and the connection
/// is theirs to suspend or disconnect. Application permissions (client credentials, tenant-wide
/// <c>Mail.Read</c>) are deliberately not implemented — see
/// <c>docs/MailCalendarIntegrations.md</c>.
/// </para>
/// </summary>
public sealed class GraphMailProvider : IMailProvider
{
    internal const string InboxFolder = "inbox";
    internal const string SentFolder = "sentitems";

    private readonly GraphMailSettings? settings;
    private readonly GraphTokenClient? tokenClient;
    private readonly IGraphMailClient? client;

    /// <summary>Constructs a usable provider.</summary>
    internal GraphMailProvider(
        string key,
        string? displayName,
        GraphMailSettings settings,
        GraphTokenClient tokenClient,
        IGraphMailClient client,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        Key = key;
        DisplayName = displayName ?? "Microsoft 365";
        this.settings = settings;
        this.tokenClient = tokenClient;
        this.client = client;

        // Injectable so tests exercise the sent-copy lookup without actually waiting.
        this.delay = delay ?? ((d, ct) => Task.Delay(d, ct));
    }

    private readonly Func<TimeSpan, CancellationToken, Task> delay = (d, ct) => Task.Delay(d, ct);

    /// <summary>
    /// Waits before each attempt to find a just-sent message in Sent Items. Graph saves the copy
    /// asynchronously, usually within a second or two; about five seconds in total bounds how long a
    /// user waits on the Send button before the send is reported as unconfirmed — which is not a
    /// failure, the message has gone.
    /// </summary>
    internal static readonly TimeSpan[] SentCopyLookupDelays =
    {
        TimeSpan.FromMilliseconds(500),
        TimeSpan.FromMilliseconds(1500),
        TimeSpan.FromSeconds(3)
    };

    /// <summary>
    /// Constructs an unusable provider that reports why. Keeps a misconfigured entry visible in the
    /// UI instead of silently absent.
    /// </summary>
    internal GraphMailProvider(string key, string? displayName, string unavailableReason)
    {
        Key = key;
        DisplayName = displayName ?? "Microsoft 365";
        UnavailableReason = unavailableReason;
    }

    public string Key { get; }

    public string ProviderType => GraphMailSettings.ProviderTypeName;

    public string DisplayName { get; }

    /// <summary>
    /// Note the absence of <see cref="MailProviderCapabilities.TokenRevocation"/>: Entra ID exposes
    /// no RFC 7009 revocation endpoint for refresh tokens. Disconnecting deletes our stored copy;
    /// the user withdraws the grant itself from their Microsoft account. Declaring a capability we
    /// cannot honour would let callers believe a token had been killed at the provider when it had
    /// not.
    /// </summary>
    public MailProviderCapabilities Capabilities =>
        MailProviderCapabilities.Search |
        MailProviderCapabilities.IncrementalSync |
        MailProviderCapabilities.PushNotifications |
        MailProviderCapabilities.Send;

    public bool IsAvailable => settings is not null;

    public string? UnavailableReason { get; }

    // ---- Authorization --------------------------------------------------------------------

    public Uri BuildAuthorizationUrl(MailAuthorizationRequest request)
        => Tokens().BuildAuthorizationUrl(request);

    public Task<MailTokenSet> ExchangeAuthorizationCodeAsync(
        string code, string redirectUri, string? codeVerifier = null,
        CancellationToken cancellationToken = default)
        => Tokens().ExchangeCodeAsync(code, redirectUri, codeVerifier, cancellationToken);

    public Task<MailTokenSet> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
        => Tokens().RefreshAsync(refreshToken, cancellationToken);

    /// <summary>
    /// No-op. Entra ID has no refresh-token revocation endpoint, which is why
    /// <see cref="MailProviderCapabilities.TokenRevocation"/> is not declared. The caller still
    /// deletes its stored credential, so the token becomes unusable by this application.
    /// </summary>
    public Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public async Task<MailAccountInfo> GetAccountAsync(
        MailCredential credential, CancellationToken cancellationToken = default)
    {
        var user = await Client().GetMeAsync(credential.AccessToken, cancellationToken).ConfigureAwait(false);

        // `mail` is null for accounts without a provisioned mailbox alias; userPrincipalName is the
        // fallback Graph itself documents.
        var address = user?.Mail ?? user?.UserPrincipalName;

        if (string.IsNullOrWhiteSpace(address))
        {
            throw new MailProviderException(
                "Microsoft Graph returned no mailbox address for this account. " +
                "The signed-in account may not have an Exchange Online mailbox.");
        }

        return new MailAccountInfo
        {
            EmailAddress = address!,
            DisplayName = user?.DisplayName,
            ExternalAccountId = user?.Id
        };
    }

    public async Task<MailDiagnosticResult> CheckConnectivityAsync(
        MailCredential credential, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        if (settings is null)
        {
            return MailDiagnosticResult.Failed(UnavailableReason ?? "Provider is not configured.", stopwatch.Elapsed);
        }

        try
        {
            var account = await GetAccountAsync(credential, cancellationToken).ConfigureAwait(false);
            return MailDiagnosticResult.Ok(account.EmailAddress, stopwatch.Elapsed);
        }
        catch (MailAuthorizationRequiredException ex)
        {
            return MailDiagnosticResult.Failed(ex.Message, stopwatch.Elapsed, requiresReauthorization: true);
        }
        catch (MailThrottledException ex)
        {
            return MailDiagnosticResult.Failed(
                $"Microsoft Graph is throttling this mailbox; retry after {ex.RetryAfter?.TotalSeconds ?? 0:N0}s.",
                stopwatch.Elapsed);
        }
        catch (Exception ex)
        {
            // Contract: diagnostics never throw. A transport failure is the answer, not an error.
            return MailDiagnosticResult.Failed(ex.Message, stopwatch.Elapsed);
        }
    }

    // ---- Reading --------------------------------------------------------------------------

    /// <summary>
    /// Participant search via Graph's KQL <c>$search</c>.
    /// <para>
    /// Graph forbids combining <c>$search</c> with <c>$filter</c> or <c>$orderby</c> on messages, so
    /// the date bounds in <see cref="MailSearchQuery"/> are applied here after mapping, and result
    /// ordering is Graph's relevance order rather than chronological.
    /// </para>
    /// <para>
    /// Graph often returns short pages. Rather than stopping at the first one, this follows
    /// next-links until the caller's page size is satisfied or Graph runs out — otherwise a caller
    /// paging on "did I get a full page?" would terminate early and silently miss history.
    /// </para>
    /// </summary>
    public async Task<MailMessagePage> SearchAsync(
        MailCredential credential,
        MailSearchQuery query,
        string? pageCursor = null,
        CancellationToken cancellationToken = default)
    {
        if (query.ParticipantAddresses.Count == 0)
        {
            throw new MailProviderException(
                "A participant search requires at least one address. An unfiltered mailbox query is not supported.");
        }

        var collected = new List<MailMessage>();
        var link = pageCursor;
        var pageSize = Math.Max(1, query.PageSize);

        while (true)
        {
            var batch = await Client()
                .SearchAsync(credential.AccessToken, query.ParticipantAddresses, pageSize, link, cancellationToken)
                .ConfigureAwait(false);

            foreach (var graphMessage in batch.Messages)
            {
                var mapped = GraphMessageMapper.Map(graphMessage, Key);
                if (mapped is not null && WithinBounds(mapped, query))
                {
                    collected.Add(mapped);
                }
            }

            link = batch.NextLink;

            if (link is null || collected.Count >= pageSize)
            {
                break;
            }
        }

        return new MailMessagePage
        {
            Messages = collected,
            NextPageCursor = link
        };
    }

    private static bool WithinBounds(MailMessage message, MailSearchQuery query)
        => (query.SinceUtc is null || message.SentAtUtc >= query.SinceUtc)
           && (query.UntilUtc is null || message.SentAtUtc <= query.UntilUtc);

    public async Task<MailMessage?> GetMessageAsync(
        MailCredential credential,
        string providerMessageId,
        CancellationToken cancellationToken = default)
    {
        var message = await Client()
            .GetMessageAsync(credential.AccessToken, providerMessageId, cancellationToken)
            .ConfigureAwait(false);

        return message is null ? null : GraphMessageMapper.Map(message, Key);
    }

    /// <summary>
    /// Walks Inbox then SentItems, so a run covers both received and sent mail.
    /// <para>
    /// Graph has no mailbox-wide message delta — it is per folder — so the two folders are walked in
    /// sequence and both delta links are carried in the opaque cursor. The durable watermark is only
    /// emitted once <em>both</em> folders are exhausted; emitting it after the Inbox would lose every
    /// sent message in the run. Every other page carries a <see cref="MailSyncPage.Checkpoint"/>
    /// that resumes exactly where the run stopped, so a run cut short by the caller's page budget
    /// continues next time instead of starting over (which is how Sent Items used to be starved).
    /// </para>
    /// <para>
    /// A folder with no delta link yet starts with a delta round trip filtered to mail received
    /// since <see cref="MailWatermark.SinceUtc"/> (or from now, for <see cref="MailWatermark.None"/>).
    /// </para>
    /// </summary>
    public async Task<MailSyncPage> ListSinceAsync(
        MailCredential credential,
        MailWatermark watermark,
        string? pageCursor = null,
        CancellationToken cancellationToken = default)
    {
        var cursor = GraphSyncCursor.Parse(pageCursor) ?? GraphSyncCursor.FromWatermark(watermark);
        var folder = cursor.Phase == GraphSyncCursor.SentPhase ? SentFolder : InboxFolder;
        var storedDelta = cursor.Phase == GraphSyncCursor.SentPhase ? cursor.SentDeltaLink : cursor.InboxDeltaLink;

        GraphMessageBatch batch;
        try
        {
            batch = await FetchAsync(credential, folder, cursor, storedDelta, watermark, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (GraphSyncStateExpiredException)
        {
            // Not an error. The caller re-runs with a bounded timestamp window instead of a
            // full re-crawl.
            return new MailSyncPage { WatermarkExpired = true };
        }

        var messages = new List<MailMessage>(batch.Messages.Count);
        foreach (var graphMessage in batch.Messages)
        {
            var mapped = GraphMessageMapper.Map(graphMessage, Key);
            if (mapped is not null)
            {
                messages.Add(mapped);
            }
        }

        // More pages in this folder — stay in the phase.
        if (!string.IsNullOrEmpty(batch.NextLink))
        {
            cursor.NextLink = batch.NextLink;
            return Continue(messages, cursor);
        }

        // A delta round trip always ends with a delta link. Without one there is nothing to resume
        // from, and pretending otherwise is how a mailbox ends up re-reading the same pages forever.
        if (string.IsNullOrEmpty(batch.DeltaLink))
        {
            throw new MailProviderException(
                $"Microsoft Graph ended a delta round trip for '{folder}' without a delta link.");
        }

        cursor.NextLink = null;
        if (cursor.Phase == GraphSyncCursor.SentPhase)
        {
            cursor.SentDeltaLink = batch.DeltaLink;
            return new MailSyncPage { Messages = messages, Watermark = cursor.ToWatermark() };
        }

        cursor.InboxDeltaLink = batch.DeltaLink;
        cursor.Phase = GraphSyncCursor.SentPhase;
        return Continue(messages, cursor);
    }

    private static MailSyncPage Continue(List<MailMessage> messages, GraphSyncCursor cursor)
    {
        var serialized = cursor.Serialize();
        return new MailSyncPage
        {
            Messages = messages,
            NextPageCursor = serialized,
            Checkpoint = MailWatermark.FromCursor(serialized)
        };
    }

    private async Task<GraphMessageBatch> FetchAsync(
        MailCredential credential,
        string folder,
        GraphSyncCursor cursor,
        string? storedDelta,
        MailWatermark watermark,
        CancellationToken cancellationToken)
    {
        var graph = Client();

        if (!string.IsNullOrEmpty(cursor.NextLink))
        {
            return await graph.FollowLinkAsync(credential.AccessToken, cursor.NextLink!, cancellationToken)
                .ConfigureAwait(false);
        }

        if (!string.IsNullOrEmpty(storedDelta))
        {
            return await graph.FollowLinkAsync(credential.AccessToken, storedDelta!, cancellationToken)
                .ConfigureAwait(false);
        }

        // No delta link for this folder yet: start one. A first sync starts from now, so connecting
        // a mailbox does not read its history (that is backfill's job).
        var since = watermark.SinceUtc ?? DateTime.UtcNow.Subtract(FirstSyncOverlap);

        try
        {
            return await graph.StartDeltaAsync(credential.AccessToken, folder, since, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (MailProviderException ex) when (IsBadRequest(ex))
        {
            // Graph refused the date filter. Walk the folder unfiltered instead: slower, but the
            // caller saves a checkpoint per page, so it finishes over a few runs rather than never.
            return await graph.StartDeltaAsync(credential.AccessToken, folder, null, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>Overlap for a first sync's starting point, so mail arriving during connect is not missed.</summary>
    internal static readonly TimeSpan FirstSyncOverlap = TimeSpan.FromMinutes(5);

    private static bool IsBadRequest(MailProviderException ex)
        => ex is not MailThrottledException and not MailAuthorizationRequiredException
           && ex.InnerException is Microsoft.Graph.Models.ODataErrors.ODataError { ResponseStatusCode: 400 };

    // ---- Sending --------------------------------------------------------------------------

    /// <summary>
    /// Sends through <c>sendMail</c> (needs only <c>Mail.Send</c>), then reads the Sent Items copy
    /// back by <c>internetMessageId</c> to confirm Graph kept the caller's id.
    /// <para>
    /// Once <c>sendMail</c> has returned, this never throws: the message is gone, and failing now
    /// would invite the caller to send it again. A lookup that fails or finds nothing yields an
    /// unconfirmed result instead.
    /// </para>
    /// </summary>
    public async Task<MailSendResult> SendAsync(
        MailCredential credential,
        MailOutgoingMessage message,
        CancellationToken cancellationToken = default)
    {
        var graph = Client();

        if (message.To.Count == 0)
        {
            throw new MailProviderException("A message needs at least one recipient.");
        }

        if (string.IsNullOrWhiteSpace(message.InternetMessageId))
        {
            throw new MailProviderException(
                "A message needs a caller-chosen Message-ID, so it can be recorded under the key the sync will see.");
        }

        try
        {
            await graph.SendMailAsync(credential.AccessToken, GraphMessageMapper.ToGraph(message), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (MailProviderException)
        {
            // Already classified by the retry policy: auth, throttling, a definite 4xx rejection, or
            // an ambiguous server fault (MailSendOutcomeUnknownException).
            throw;
        }
        catch (Exception ex)
        {
            // Timeouts, dropped connections and cancellation mid-request: the request may have
            // reached Graph, so whether the message went is unknown.
            throw new MailSendOutcomeUnknownException(
                $"Sending through Microsoft Graph was interrupted ({ex.Message}); the message may or may not have gone out.",
                ex);
        }

        var sentAtUtc = DateTime.UtcNow;
        var copy = await FindSentCopyAsync(graph, credential, message.InternetMessageId).ConfigureAwait(false);
        var mapped = copy is null ? null : GraphMessageMapper.Map(copy, Key);

        if (mapped is null)
        {
            return new MailSendResult
            {
                InternetMessageId = message.InternetMessageId,
                IsConfirmed = false,
                SentAtUtc = sentAtUtc
            };
        }

        return new MailSendResult
        {
            InternetMessageId = mapped.InternetMessageId,
            IsConfirmed = true,
            ProviderMessageId = mapped.ProviderMessageId,
            ThreadId = mapped.ThreadId,
            WebLink = mapped.WebLink,
            SentAtUtc = mapped.SentAtUtc == default ? sentAtUtc : mapped.SentAtUtc
        };
    }

    /// <summary>
    /// Best effort, and deliberately not tied to the caller's cancellation token: the send has
    /// already happened, so a cancelled request should still get an honest result rather than an
    /// exception.
    /// </summary>
    private async Task<Microsoft.Graph.Models.Message?> FindSentCopyAsync(
        IGraphMailClient graph, MailCredential credential, string internetMessageId)
    {
        foreach (var wait in SentCopyLookupDelays)
        {
            try
            {
                await delay(wait, CancellationToken.None).ConfigureAwait(false);

                var copy = await graph
                    .FindSentMessageAsync(credential.AccessToken, internetMessageId, CancellationToken.None)
                    .ConfigureAwait(false);

                if (copy is not null)
                {
                    return copy;
                }
            }
            catch (Exception)
            {
                // A failed lookup is the same answer as an empty one: unconfirmed.
                return null;
            }
        }

        return null;
    }

    // ---- Push notifications ---------------------------------------------------------------

    public async Task<MailSubscription> CreateSubscriptionAsync(
        MailCredential credential,
        MailSubscriptionRequest request,
        CancellationToken cancellationToken = default)
    {
        var expiry = request.RequestedExpiryUtc ?? DateTime.UtcNow.Add(GraphMailClient.MaxSubscriptionLifetime);

        var subscription = await Client()
            .CreateSubscriptionAsync(
                credential.AccessToken, request.NotificationUrl, request.ClientState,
                new DateTimeOffset(DateTime.SpecifyKind(expiry, DateTimeKind.Utc)), cancellationToken)
            .ConfigureAwait(false);

        return ToSubscription(subscription);
    }

    public async Task<MailSubscription> RenewSubscriptionAsync(
        MailCredential credential,
        string subscriptionId,
        DateTime? requestedExpiryUtc = null,
        CancellationToken cancellationToken = default)
    {
        var expiry = requestedExpiryUtc ?? DateTime.UtcNow.Add(GraphMailClient.MaxSubscriptionLifetime);

        var subscription = await Client()
            .RenewSubscriptionAsync(
                credential.AccessToken, subscriptionId,
                new DateTimeOffset(DateTime.SpecifyKind(expiry, DateTimeKind.Utc)), cancellationToken)
            .ConfigureAwait(false);

        return ToSubscription(subscription);
    }

    public Task RemoveSubscriptionAsync(
        MailCredential credential,
        string subscriptionId,
        CancellationToken cancellationToken = default)
        => Client().DeleteSubscriptionAsync(credential.AccessToken, subscriptionId, cancellationToken);

    /// <summary>
    /// Both notification entry points work even when the provider is unconfigured — they are reached
    /// from an anonymous endpoint, so they must never throw and must never touch the network.
    /// </summary>
    public string? GetSubscriptionValidationResponse(IReadOnlyDictionary<string, string?> queryParameters)
        => GraphNotificationParser.GetValidationResponse(queryParameters);

    public IReadOnlyList<MailNotification> ParseNotifications(string requestBody)
        => GraphNotificationParser.Parse(requestBody);

    private static MailSubscription ToSubscription(Microsoft.Graph.Models.Subscription? subscription)
    {
        if (subscription?.Id is null)
        {
            throw new MailProviderException("Microsoft Graph returned no subscription identifier.");
        }

        return new MailSubscription
        {
            SubscriptionId = subscription.Id,

            // Graph clamps the requested expiry to its own maximum, so the response is
            // authoritative — never assume the request was honoured verbatim.
            ExpiresAtUtc = subscription.ExpirationDateTime?.UtcDateTime ?? DateTime.UtcNow
        };
    }

    // ---- Guards ----------------------------------------------------------------------------

    private GraphTokenClient Tokens()
        => tokenClient ?? throw Unusable();

    private IGraphMailClient Client()
        => client ?? throw Unusable();

    private MailProviderException Unusable()
        => new($"Mail provider '{Key}' is not usable: {UnavailableReason}");
}
