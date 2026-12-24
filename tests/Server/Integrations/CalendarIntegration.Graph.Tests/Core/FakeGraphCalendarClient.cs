// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Graph.Models.ODataErrors;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Tests.Core;

/// <summary>
/// Scripted <see cref="IGraphCalendarClient"/>. Lets the provider's orchestration — participant
/// filtering, page walking, cursor bookkeeping — be tested without an HTTP stack.
/// </summary>
internal class FakeGraphCalendarClient : IGraphCalendarClient
{
    private readonly Queue<GraphEventBatch> viewBatches = new();
    private readonly Dictionary<string, GraphEventBatch> linkResponses = new();
    private GraphEventBatch? seedResponse;

    public List<string> Calls { get; } = new();

    public GraphModels.Event? SingleEvent { get; set; }

    /// <summary>When set, the next delta fetch throws the internal expired-cursor signal.</summary>
    public bool DeltaExpired { get; set; }

    public FakeGraphCalendarClient EnqueueView(GraphEventBatch batch)
    {
        viewBatches.Enqueue(batch);
        return this;
    }

    public FakeGraphCalendarClient OnLink(string link, GraphEventBatch batch)
    {
        linkResponses[link] = batch;
        return this;
    }

    public FakeGraphCalendarClient OnSeed(GraphEventBatch batch)
    {
        seedResponse = batch;
        return this;
    }

    public Task<GraphEventBatch> CalendarViewAsync(
        string accessToken, DateTime startUtc, DateTime endUtc, int pageSize,
        string? nextLink, CancellationToken cancellationToken)
    {
        Calls.Add($"View:{nextLink ?? "start"}");

        if (nextLink is not null && linkResponses.TryGetValue(nextLink, out var scripted))
        {
            return Task.FromResult(scripted);
        }

        return Task.FromResult(viewBatches.Count > 0 ? viewBatches.Dequeue() : new GraphEventBatch());
    }

    public Task<GraphModels.Event?> GetEventAsync(string accessToken, string eventId, CancellationToken cancellationToken)
    {
        Calls.Add($"GetEvent:{eventId}");
        return Task.FromResult(SingleEvent);
    }

    public Task<GraphEventBatch> SeedCalendarViewDeltaAsync(
        string accessToken, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken)
    {
        Calls.Add("Seed");
        if (DeltaExpired)
        {
            throw new GraphCalendarSyncStateExpiredException(new ODataError());
        }

        return Task.FromResult(seedResponse ?? new GraphEventBatch { DeltaLink = "delta://seeded" });
    }

    public Task<GraphEventBatch> FollowDeltaLinkAsync(string accessToken, string link, CancellationToken cancellationToken)
    {
        Calls.Add($"FollowDelta:{link}");
        if (DeltaExpired)
        {
            throw new GraphCalendarSyncStateExpiredException(new ODataError());
        }

        return Task.FromResult(linkResponses.TryGetValue(link, out var batch) ? batch : new GraphEventBatch());
    }

    public Task<GraphEventBatch> FollowViewLinkAsync(string accessToken, string link, CancellationToken cancellationToken)
    {
        Calls.Add($"FollowView:{link}");
        return Task.FromResult(linkResponses.TryGetValue(link, out var batch) ? batch : new GraphEventBatch());
    }
}
