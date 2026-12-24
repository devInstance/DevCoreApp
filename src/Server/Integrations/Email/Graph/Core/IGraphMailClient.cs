// Copyright (c) DevInstance LLC. All rights reserved.

using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// The seam between <see cref="GraphMailProvider"/> and the Graph SDK.
/// <para>
/// Internal, and it still speaks Graph types — that is fine, because it never escapes this
/// assembly. Its purpose is to let the provider's orchestration (phase walking, paging, cursor
/// bookkeeping) be tested without an HTTP stack or a Kiota request pipeline.
/// </para>
/// </summary>
internal interface IGraphMailClient
{
    /// <summary>Reads the signed-in user, for mailbox address lookup and connectivity checks.</summary>
    Task<GraphModels.User?> GetMeAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Server-side participant search across the mailbox. <paramref name="nextLink"/> continues a
    /// previous response; null starts fresh.
    /// </summary>
    Task<GraphMessageBatch> SearchAsync(
        string accessToken,
        IReadOnlyList<string> participantAddresses,
        int pageSize,
        string? nextLink,
        CancellationToken cancellationToken);

    /// <summary>Fetches one message including its body.</summary>
    Task<GraphModels.Message?> GetMessageAsync(
        string accessToken,
        string messageId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Starts a delta round trip for a folder. With <paramref name="receivedSinceUtc"/> it returns
    /// only messages received since then (Graph's <c>receivedDateTime ge</c> filter on message
    /// delta) and ends with a delta link scoped to that window; with null it pages through the
    /// whole folder.
    /// <para>
    /// This replaced a <c>$deltatoken=latest</c> seed. In production no sync that started from it
    /// ever saved a delta link: every run paged the Inbox from the start, ran out of its
    /// page budget, and never reached Sent Items.
    /// </para>
    /// </summary>
    Task<GraphMessageBatch> StartDeltaAsync(
        string accessToken,
        string wellKnownFolder,
        DateTime? receivedSinceUtc,
        CancellationToken cancellationToken);

    /// <summary>Continues a delta or next link produced by a previous call.</summary>
    Task<GraphMessageBatch> FollowLinkAsync(
        string accessToken,
        string link,
        CancellationToken cancellationToken);

    /// <summary>
    /// <c>POST /me/sendMail</c>, saving a copy to Sent Items. Not retried on server faults — see
    /// <see cref="GraphRetryPolicy"/>'s <c>idempotent</c> flag.
    /// </summary>
    Task SendMailAsync(
        string accessToken,
        GraphModels.Message message,
        CancellationToken cancellationToken);

    /// <summary>
    /// Finds the Sent Items copy carrying <paramref name="internetMessageId"/>, or null when there is
    /// none (yet). Used to confirm a send and learn the copy's id, conversation and web link.
    /// </summary>
    Task<GraphModels.Message?> FindSentMessageAsync(
        string accessToken,
        string internetMessageId,
        CancellationToken cancellationToken);

    Task<GraphModels.Subscription?> CreateSubscriptionAsync(
        string accessToken,
        string notificationUrl,
        string clientState,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken);

    Task<GraphModels.Subscription?> RenewSubscriptionAsync(
        string accessToken,
        string subscriptionId,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken);

    Task DeleteSubscriptionAsync(
        string accessToken,
        string subscriptionId,
        CancellationToken cancellationToken);
}
