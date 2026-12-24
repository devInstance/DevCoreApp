// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Graph;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Kiota.Abstractions.Authentication;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// The real <see cref="IGraphCalendarClient"/>, backed by <see cref="GraphServiceClient"/>.
/// <para>
/// Every call is wrapped in <see cref="GraphRetryPolicy"/>, so throttling and transient 5xx are
/// handled here and Graph's own <c>Retry-After</c> is honoured. Times are requested in UTC via the
/// <c>Prefer: outlook.timezone</c> header; bodies are requested as plain text.
/// </para>
/// </summary>
internal sealed class GraphCalendarClient : IGraphCalendarClient
{
    /// <summary>
    /// Fields fetched for collection responses. Bodies are excluded — only events matched to a known
    /// contact are ever stored, and <see cref="GetEventAsync"/> fetches the body for those.
    /// </summary>
    private static readonly string[] CollectionSelect =
    {
        "id", "iCalUId", "seriesMasterId", "subject", "bodyPreview", "start", "end", "isAllDay",
        "location", "isOnlineMeeting", "onlineMeeting", "organizer", "attendees", "responseStatus",
        "isCancelled", "webLink", "originalStart"
    };

    private static readonly string[] SingleSelect = CollectionSelect.Concat(new[] { "body" }).ToArray();

    private const string PreferUtc = "outlook.timezone=\"UTC\"";
    private const string PreferTextBody = "outlook.body-content-type=\"text\"";

    private readonly GraphCalendarSettings settings;
    private readonly IHttpClientFactory httpClientFactory;
    private readonly GraphRetryPolicy retryPolicy;

    public const string HttpClientName = "GraphCalendarApi";

    public GraphCalendarClient(
        GraphCalendarSettings settings,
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

    public Task<GraphEventBatch> CalendarViewAsync(
        string accessToken,
        DateTime startUtc,
        DateTime endUtc,
        int pageSize,
        string? nextLink,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        if (!string.IsNullOrWhiteSpace(nextLink))
        {
            return FollowViewLinkAsync(accessToken, nextLink!, cancellationToken);
        }

        return retryPolicy.ExecuteAsync(async ct =>
        {
            var response = await graph.Me.CalendarView.GetAsync(rc =>
            {
                rc.QueryParameters.StartDateTime = startUtc.ToString("o");
                rc.QueryParameters.EndDateTime = endUtc.ToString("o");
                rc.QueryParameters.Select = CollectionSelect;
                rc.QueryParameters.Top = pageSize;
                rc.Headers.Add("Prefer", PreferUtc);
            }, ct).ConfigureAwait(false);

            return new GraphEventBatch
            {
                Events = response?.Value ?? new List<GraphModels.Event>(),
                NextLink = response?.OdataNextLink
            };
        }, cancellationToken);
    }

    public Task<GraphModels.Event?> GetEventAsync(
        string accessToken,
        string eventId,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        return retryPolicy.ExecuteAsync(async ct =>
        {
            try
            {
                return await graph.Me.Events[eventId].GetAsync(rc =>
                {
                    rc.QueryParameters.Select = SingleSelect;
                    rc.Headers.Add("Prefer", PreferUtc);
                    rc.Headers.Add("Prefer", PreferTextBody);
                }, ct).ConfigureAwait(false);
            }
            catch (ODataError error) when (error.ResponseStatusCode == 404)
            {
                // The port's contract: a deleted event is null, not a failure. Deciding that a
                // meeting is gone depends on telling these two apart.
                return null;
            }
        }, cancellationToken);
    }

    public Task<GraphEventBatch> SeedCalendarViewDeltaAsync(
        string accessToken,
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        // calendarView/delta requires the window in the URL. Unlike the mail folder delta there is
        // no $deltatoken=latest for calendarView, so this first call returns the events currently in
        // the forward window — which is exactly what we want (the near-future meetings for the card).
        // History is backfill's job, which is why the window's lower bound sits near "now".
        var seedUrl = $"{settings.BaseUrl.TrimEnd('/')}/me/calendarView/delta" +
                      $"?startDateTime={Uri.EscapeDataString(startUtc.ToString("o"))}" +
                      $"&endDateTime={Uri.EscapeDataString(endUtc.ToString("o"))}" +
                      $"&$select={string.Join(',', CollectionSelect)}";

        return retryPolicy.ExecuteAsync(async ct =>
        {
            var response = await graph.Me.CalendarView.Delta
                .WithUrl(seedUrl)
                .GetAsDeltaGetResponseAsync(rc => rc.Headers.Add("Prefer", PreferUtc), ct)
                .ConfigureAwait(false);

            return new GraphEventBatch
            {
                Events = response?.Value ?? new List<GraphModels.Event>(),
                NextLink = response?.OdataNextLink,
                DeltaLink = response?.OdataDeltaLink
            };
        }, cancellationToken);
    }

    public Task<GraphEventBatch> FollowDeltaLinkAsync(
        string accessToken,
        string link,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        return retryPolicy.ExecuteAsync(async ct =>
        {
            var response = await graph.Me.CalendarView.Delta
                .WithUrl(link)
                .GetAsDeltaGetResponseAsync(rc => rc.Headers.Add("Prefer", PreferUtc), ct)
                .ConfigureAwait(false);

            return new GraphEventBatch
            {
                Events = response?.Value ?? new List<GraphModels.Event>(),
                NextLink = response?.OdataNextLink,
                DeltaLink = response?.OdataDeltaLink
            };
        }, cancellationToken);
    }

    public Task<GraphEventBatch> FollowViewLinkAsync(
        string accessToken,
        string link,
        CancellationToken cancellationToken)
    {
        var graph = CreateClient(accessToken);

        return retryPolicy.ExecuteAsync(async ct =>
        {
            var response = await graph.Me.CalendarView
                .WithUrl(link)
                .GetAsync(rc => rc.Headers.Add("Prefer", PreferUtc), ct)
                .ConfigureAwait(false);

            return new GraphEventBatch
            {
                Events = response?.Value ?? new List<GraphModels.Event>(),
                NextLink = response?.OdataNextLink
            };
        }, cancellationToken);
    }

    /// <summary>
    /// Hands Kiota a token we already hold. The credential lifecycle lives in the mail port's
    /// credential store and resolver — this exists only to satisfy the SDK's auth contract.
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
