// Copyright (c) DevInstance LLC. All rights reserved.

using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;
using DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Tests.Core;

/// <summary>
/// Scripted <see cref="IGraphMailClient"/>. Lets the provider's orchestration — page walking,
/// folder phases, cursor bookkeeping — be tested without an HTTP stack.
/// </summary>
internal class FakeGraphMailClient : IGraphMailClient
{
    private readonly Queue<GraphMessageBatch> searchBatches = new();
    private readonly Dictionary<string, GraphMessageBatch> linkResponses = new();
    private readonly Dictionary<string, GraphMessageBatch> startResponses = new();

    public List<string> Calls { get; } = new();

    public GraphModels.User? User { get; set; } = new() { Mail = "rep@contoso.com", DisplayName = "Rep", Id = "u1" };

    public Exception? GetMeThrows { get; set; }

    public GraphModels.Message? SingleMessage { get; set; }

    public FakeGraphMailClient EnqueueSearch(GraphMessageBatch batch)
    {
        searchBatches.Enqueue(batch);
        return this;
    }

    public FakeGraphMailClient OnLink(string link, GraphMessageBatch batch)
    {
        linkResponses[link] = batch;
        return this;
    }

    /// <summary>What a delta start for <paramref name="folder"/> returns (filtered or not).</summary>
    public FakeGraphMailClient OnStart(string folder, GraphMessageBatch batch)
    {
        startResponses[folder] = batch;
        return this;
    }

    /// <summary>The <c>receivedSinceUtc</c> of every delta start, in order; null for an unfiltered one.</summary>
    public List<DateTime?> StartSince { get; } = new();

    /// <summary>Thrown by a date-filtered delta start, to stand in for Graph refusing the filter.</summary>
    public Exception? FilteredStartThrows { get; set; }

    public Task<GraphModels.User?> GetMeAsync(string accessToken, CancellationToken cancellationToken)
    {
        Calls.Add("GetMe");
        return GetMeThrows is not null ? Task.FromException<GraphModels.User?>(GetMeThrows) : Task.FromResult(User);
    }

    public Task<GraphMessageBatch> SearchAsync(
        string accessToken, IReadOnlyList<string> participantAddresses, int pageSize,
        string? nextLink, CancellationToken cancellationToken)
    {
        Calls.Add($"Search:{nextLink ?? "start"}");

        if (nextLink is not null && linkResponses.TryGetValue(nextLink, out var scripted))
        {
            return Task.FromResult(scripted);
        }

        return Task.FromResult(searchBatches.Count > 0 ? searchBatches.Dequeue() : new GraphMessageBatch());
    }

    public Task<GraphModels.Message?> GetMessageAsync(
        string accessToken, string messageId, CancellationToken cancellationToken)
    {
        Calls.Add($"GetMessage:{messageId}");
        return Task.FromResult(SingleMessage);
    }

    public Task<GraphMessageBatch> StartDeltaAsync(
        string accessToken, string wellKnownFolder, DateTime? receivedSinceUtc, CancellationToken cancellationToken)
    {
        Calls.Add(receivedSinceUtc is null ? $"Start:{wellKnownFolder}:all" : $"Start:{wellKnownFolder}");
        StartSince.Add(receivedSinceUtc);

        if (receivedSinceUtc is not null && FilteredStartThrows is not null)
        {
            return Task.FromException<GraphMessageBatch>(FilteredStartThrows);
        }

        return Task.FromResult(startResponses.TryGetValue(wellKnownFolder, out var batch)
            ? batch
            : new GraphMessageBatch { DeltaLink = $"delta://{wellKnownFolder}/started" });
    }

    public virtual Task<GraphMessageBatch> FollowLinkAsync(
        string accessToken, string link, CancellationToken cancellationToken)
    {
        Calls.Add($"Follow:{link}");
        return Task.FromResult(linkResponses.TryGetValue(link, out var batch) ? batch : new GraphMessageBatch());
    }

    /// <summary>Every message posted to sendMail, in order.</summary>
    public List<GraphModels.Message> SentMessages { get; } = new();

    public Exception? SendThrows { get; set; }

    /// <summary>
    /// What each sent-copy lookup returns, in order; null entries mean "not there yet". Once
    /// exhausted, lookups return nothing.
    /// </summary>
    public Queue<GraphModels.Message?> SentCopyLookups { get; } = new();

    public Exception? FindSentThrows { get; set; }

    public Task SendMailAsync(string accessToken, GraphModels.Message message, CancellationToken cancellationToken)
    {
        Calls.Add("SendMail");
        if (SendThrows is not null)
        {
            return Task.FromException(SendThrows);
        }

        SentMessages.Add(message);
        return Task.CompletedTask;
    }

    public Task<GraphModels.Message?> FindSentMessageAsync(
        string accessToken, string internetMessageId, CancellationToken cancellationToken)
    {
        Calls.Add($"FindSent:{internetMessageId}");
        if (FindSentThrows is not null)
        {
            return Task.FromException<GraphModels.Message?>(FindSentThrows);
        }

        return Task.FromResult(SentCopyLookups.Count > 0 ? SentCopyLookups.Dequeue() : null);
    }

    public Task<GraphModels.Subscription?> CreateSubscriptionAsync(
        string accessToken, string notificationUrl, string clientState,
        DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        Calls.Add("CreateSubscription");
        return Task.FromResult<GraphModels.Subscription?>(new GraphModels.Subscription
        {
            Id = "sub-1",
            // Graph clamps to its own maximum; the fake mimics that so callers cannot assume
            // the requested expiry was honoured.
            ExpirationDateTime = DateTimeOffset.UtcNow.AddMinutes(4230)
        });
    }

    public Task<GraphModels.Subscription?> RenewSubscriptionAsync(
        string accessToken, string subscriptionId, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        Calls.Add($"RenewSubscription:{subscriptionId}");
        return Task.FromResult<GraphModels.Subscription?>(new GraphModels.Subscription
        {
            Id = subscriptionId,
            ExpirationDateTime = expiresAt
        });
    }

    public Task DeleteSubscriptionAsync(string accessToken, string subscriptionId, CancellationToken cancellationToken)
    {
        Calls.Add($"DeleteSubscription:{subscriptionId}");
        return Task.CompletedTask;
    }
}
