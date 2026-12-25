using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Shared.Model.Core.Webhooks;
using DevInstance.LogScope;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.Webhooks;

[BlazorService]
public class WebhookDispatcher : IWebhookDispatcher
{
    private readonly IQueryRepositoryFactory _repositoryFactory;
    private readonly IBackgroundWorker _backgroundWorker;
    private readonly IOperationContext _operationContext;
    private readonly IScopeLog _log;

    public WebhookDispatcher(
        IScopeManager logManager,
        IQueryRepositoryFactory repositoryFactory,
        IBackgroundWorker backgroundWorker,
        IOperationContext operationContext)
    {
        _log = logManager.CreateLogger(this);
        _repositoryFactory = repositoryFactory;
        _backgroundWorker = backgroundWorker;
        _operationContext = operationContext;
    }

    public async Task DispatchAsync(string eventType, object eventPayload)
    {
        using var l = _log.TraceScope();

        // One unit of work per dispatch (UnitOfWork.md). Dispatch is called from inside other
        // services' operations, so it must not share the request's scoped context with them.
        await using var repo = _repositoryFactory.Create();

        // A subscription of an organization gets the events of that organization only. One without an
        // organization belongs to the installation and gets all of them.
        var organizationId = _operationContext.PrimaryOrganizationId;
        var subscriptions = await repo.GetWebhookSubscriptionQuery(null!)
            .ByEventType(eventType)
            .ActiveOnly()
            .Select()
            .Where(ws => ws.OrganizationId == null || ws.OrganizationId == organizationId)
            .ToListAsync();

        if (subscriptions.Count == 0)
        {
            l.I($"No active webhook subscriptions for event '{eventType}'.");
            return;
        }

        var payloadJson = JsonSerializer.Serialize(eventPayload, eventPayload.GetType());

        foreach (var subscription in subscriptions)
        {
            // Create a WebhookDelivery record
            var deliveryQuery = repo.GetWebhookDeliveryQuery(null!);
            var delivery = deliveryQuery.CreateNew();
            delivery.SubscriptionId = subscription.Id;
            delivery.EventType = eventType;
            delivery.Payload = payloadJson;
            delivery.Status = WebhookDeliveryStatus.Pending;
            delivery.AttemptCount = 0;

            await deliveryQuery.AddAsync(delivery);

            // Submit a background job for each delivery
            await _backgroundWorker.SubmitAsync(new BackgroundRequestItem
            {
                RequestType = BackgroundRequestType.DeliverWebhook,
                Content = new WebhookDeliveryRequest
                {
                    DeliveryId = delivery.PublicId,
                    SubscriptionPublicId = subscription.PublicId,
                    EventType = eventType,
                    Payload = payloadJson
                },
                OrganizationId = _operationContext.PrimaryOrganizationId
            });

            l.I($"Webhook delivery queued: {subscription.Url} for event '{eventType}' (delivery: {delivery.PublicId})");
        }
    }
}
