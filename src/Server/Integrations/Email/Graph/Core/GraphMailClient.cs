// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Graph;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// The real <see cref="IGraphMailClient"/>, backed by <see cref="GraphServiceClient"/>.
/// <para>
/// Every call is wrapped in <see cref="GraphRetryPolicy"/>, so throttling and transient 5xx are
/// handled here rather than being every caller's problem, and Graph's own <c>Retry-After</c> is
/// honoured.
/// </para>
/// </summary>
internal sealed class GraphMailClient : IGraphMailClient
{
    /// <summary>
    /// Fields fetched for collection responses. Bodies are deliberately excluded: pulling full
    /// bodies for an entire mailbox's delta would be enormous, and only messages that match a known
    /// contact are ever stored. <see cref="GetMessageAsync"/> fetches the body for those.
    /// </summary>
    private static readonly string[] CollectionSelect =
    {
        "id", "internetMessageId", "conversationId", "subject", "bodyPreview",
        "from", "sender", "toRecipients", "ccRecipients",
        "sentDateTime", "receivedDateTime", "hasAttachments", "webLink"
    };

    private static readonly string[] SingleSelect = CollectionSelect.Concat(new[] { "body" }).ToArray();

    /// <summary>
    /// Graph caps message subscriptions at 4230 minutes (just under three days). Requesting more is
    /// rejected outright, so clamp rather than letting the caller's optimism fail the call.
    /// </summary>
    internal static readonly TimeSpan MaxSubscriptionLifetime = TimeSpan.FromMinutes(4230);

    private readonly GraphMailSettings settings;
    private readonly IHttpClientFactory httpClientFactory;
    private readonly GraphRetryPolicy retryPolicy;

    public const string HttpClientName = "GraphMailApi";

    public GraphMailClient(
        GraphMailSettings settings,
        IHttpClientFactory httpClientFactory,
        GraphRetryPolicy? retryPolicy = null)
    {
        this.settings = settings;
        this.httpClientFactory = httpClientFactory;
        this.retryPolicy = retryPolicy ?? new GraphRetryPolicy();
    }

    private GraphServiceClient CreateClient(string accessToken)
    {
        var httpClient = httpClientFactory.CreateClient(HttpClientName);
        var authProvider = new BaseBearerTokenAuthenticationProvider(new StaticAccessTokenProvider(accessToken));
        return new GraphServiceClient(httpClient, authProvider, settings.BaseUrl);
    }

    public Task<GraphModels.User?> GetMeAsync(string accessToken, CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);
        return retryPolicy.ExecuteAsync(
            ct => graph.Me.GetAsync(rc =>
            {
                rc.QueryParameters.Select = new[] { "id", "mail", "userPrincipalName", "displayName" };
            }, ct),
            cancellationToken);
    }

    public Task<GraphMessageBatch> SearchAsync(
        string accessToken,
        IReadOnlyList<string> participantAddresses,
        int pageSize,
        string? nextLink,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        if (!string.IsNullOrWhiteSpace(nextLink))
        {
            return FollowMessageLinkAsync(graph, nextLink!, cancellationToken);
        }

        // Graph's KQL participant search covers from, to and cc in one query. Note that $search
        // cannot be combined with $filter or $orderby on messages, so date bounds are applied by
        // the provider after mapping rather than server-side.
        var search = string.Join(" OR ", participantAddresses
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Select(a => $"participants:{a.Trim()}"));

        return retryPolicy.ExecuteAsync(async ct =>
        {
            var response = await graph.Me.Messages.GetAsync(rc =>
            {
                rc.QueryParameters.Search = $"\"{search}\"";
                rc.QueryParameters.Select = CollectionSelect;
                rc.QueryParameters.Top = pageSize;
            }, ct).ConfigureAwait(false);

            return new GraphMessageBatch
            {
                Messages = response?.Value ?? new List<GraphModels.Message>(),
                NextLink = response?.OdataNextLink
            };
        }, cancellationToken);
    }

    public Task<GraphModels.Message?> GetMessageAsync(
        string accessToken,
        string messageId,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        return retryPolicy.ExecuteAsync(
            ct => graph.Me.Messages[messageId].GetAsync(rc =>
            {
                rc.QueryParameters.Select = SingleSelect;

                // Ask Graph to convert the body to plain text server-side. It honours this for most
                // messages; GraphMessageMapper still falls back to local HTML stripping when it does not.
                rc.Headers.Add("Prefer", "outlook.body-content-type=\"text\"");
            }, ct),
            cancellationToken);
    }

    /// <summary>
    /// Messages per delta page. Graph's default for message delta is 10, which made one run's page
    /// budget cover only a few hundred changes.
    /// </summary>
    internal const int DeltaPageSize = 50;

    private static string DeltaPreferHeader => $"odata.maxpagesize={DeltaPageSize}";

    public Task<GraphMessageBatch> StartDeltaAsync(
        string accessToken,
        string wellKnownFolder,
        DateTime? receivedSinceUtc,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        // Built by hand and replayed through WithUrl, like the delta links themselves. The filter is
        // the one Graph allows on message delta (receivedDateTime ge), and it scopes the delta link
        // this round trip ends with, so later changes are tracked for the same window. Without it
        // the initial round trip pages through the whole folder.
        var url = $"{settings.BaseUrl.TrimEnd('/')}/me/mailFolders/{wellKnownFolder}/messages/delta" +
                  $"?$select={string.Join(',', CollectionSelect)}";

        if (receivedSinceUtc is not null)
        {
            var since = DateTime.SpecifyKind(receivedSinceUtc.Value, DateTimeKind.Utc)
                .ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
            url += $"&$filter={Uri.EscapeDataString($"receivedDateTime ge {since}")}";
        }

        return FollowLinkAsync(graph, url, cancellationToken);
    }

    public Task<GraphMessageBatch> FollowLinkAsync(
        string accessToken,
        string link,
        CancellationToken cancellationToken)
        => FollowLinkAsync(CreateClient(accessToken), link, cancellationToken);

    private Task<GraphMessageBatch> FollowLinkAsync(
        GraphServiceClient graph,
        string link,
        CancellationToken cancellationToken)
        => retryPolicy.ExecuteAsync(async ct =>
        {
            // The "inbox" segment here is inert and is NOT a folder restriction: WithUrl replaces
            // the entire URL, so this builder is only being used to get at the delta response
            // deserializer. The link itself carries the folder, which is how the same method
            // follows SentItems links too. Do not "fix" this by switching it to a folder
            // parameter — there is nothing to parameterise.
            var response = await graph.Me.MailFolders["inbox"].Messages.Delta
                .WithUrl(link)
                .GetAsDeltaGetResponseAsync(rc => rc.Headers.Add("Prefer", DeltaPreferHeader), ct)
                .ConfigureAwait(false);

            return new GraphMessageBatch
            {
                Messages = response?.Value ?? new List<GraphModels.Message>(),
                NextLink = response?.OdataNextLink,
                DeltaLink = response?.OdataDeltaLink
            };
        }, cancellationToken);

    private Task<GraphMessageBatch> FollowMessageLinkAsync(
        GraphServiceClient graph,
        string link,
        CancellationToken cancellationToken)
        => retryPolicy.ExecuteAsync(async ct =>
        {
            var response = await graph.Me.Messages
                .WithUrl(link)
                .GetAsync(cancellationToken: ct)
                .ConfigureAwait(false);

            return new GraphMessageBatch
            {
                Messages = response?.Value ?? new List<GraphModels.Message>(),
                NextLink = response?.OdataNextLink
            };
        }, cancellationToken);

    public Task SendMailAsync(
        string accessToken,
        GraphModels.Message message,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        var body = new Microsoft.Graph.Me.SendMail.SendMailPostRequestBody
        {
            Message = message,
            SaveToSentItems = true
        };

        return retryPolicy.ExecuteAsync(
            ct => graph.Me.SendMail.PostAsync(body, cancellationToken: ct),
            cancellationToken,
            idempotent: false);
    }

    public Task<GraphModels.Message?> FindSentMessageAsync(
        string accessToken,
        string internetMessageId,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        // OData string literal: a single quote is escaped by doubling it.
        var literal = internetMessageId.Replace("'", "''");

        return retryPolicy.ExecuteAsync(async ct =>
        {
            var response = await graph.Me.MailFolders[GraphMailProvider.SentFolder].Messages.GetAsync(rc =>
            {
                rc.QueryParameters.Filter = $"internetMessageId eq '{literal}'";
                rc.QueryParameters.Select = CollectionSelect;
                rc.QueryParameters.Top = 1;
            }, ct).ConfigureAwait(false);

            return response?.Value?.FirstOrDefault();
        }, cancellationToken);
    }

    public Task<GraphModels.Subscription?> CreateSubscriptionAsync(
        string accessToken,
        string notificationUrl,
        string clientState,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        var subscription = new GraphModels.Subscription
        {
            ChangeType = "created,updated",

            // Whole-mailbox rather than a single folder: a rule that files an incoming message
            // straight out of the Inbox would otherwise make it invisible to the subscription.
            Resource = "me/messages",
            NotificationUrl = notificationUrl,
            ClientState = clientState,
            ExpirationDateTime = Clamp(expiresAt)
        };

        return retryPolicy.ExecuteAsync(
            ct => graph.Subscriptions.PostAsync(subscription, cancellationToken: ct),
            cancellationToken);
    }

    public Task<GraphModels.Subscription?> RenewSubscriptionAsync(
        string accessToken,
        string subscriptionId,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        var patch = new GraphModels.Subscription { ExpirationDateTime = Clamp(expiresAt) };

        return retryPolicy.ExecuteAsync(
            ct => graph.Subscriptions[subscriptionId].PatchAsync(patch, cancellationToken: ct),
            cancellationToken);
    }

    public async Task DeleteSubscriptionAsync(
        string accessToken,
        string subscriptionId,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        try
        {
            await retryPolicy.ExecuteAsync(
                ct => graph.Subscriptions[subscriptionId].DeleteAsync(cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);
        }
        catch (MailProviderException)
        {
            // Runs on the disconnect path. An already-expired or already-deleted subscription is
            // the desired end state, so failing here would leave an account that cannot be
            // disconnected.
        }
    }

    internal static DateTimeOffset Clamp(DateTimeOffset requested)
    {
        var max = DateTimeOffset.UtcNow.Add(MaxSubscriptionLifetime);
        return requested > max ? max : requested;
    }

    /// <summary>
    /// Hands Kiota a token we already hold. The credential lifecycle lives in
    /// <c>IMailCredentialStore</c> and the connection service — this exists only to satisfy the
    /// SDK's auth contract, and deliberately does no acquisition or caching of its own.
    /// </summary>
    private sealed class StaticAccessTokenProvider : IAccessTokenProvider
    {
        private readonly string accessToken;

        public StaticAccessTokenProvider(string accessToken) => this.accessToken = accessToken;

        public AllowedHostsValidator AllowedHostsValidator { get; } = new();

        public Task<string> GetAuthorizationTokenAsync(
            Uri uri,
            Dictionary<string, object>? additionalAuthenticationContext = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult(accessToken);
    }
}
