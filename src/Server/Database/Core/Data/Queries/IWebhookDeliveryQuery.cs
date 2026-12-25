using System;
using System.Linq;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Webhooks;
using DevInstance.DevCoreApp.Shared.Model.Core.Webhooks;
using DevInstance.WebServiceToolkit.Database.Queries;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;

public interface IWebhookDeliveryQuery : IModelQuery<WebhookDelivery, IWebhookDeliveryQuery>,
        IQPageable<IWebhookDeliveryQuery>,
        IQSortable<IWebhookDeliveryQuery>
{
    IQueryable<WebhookDelivery> Select();

    /// <summary>Only what the filter lets an administrator see.</summary>
    IWebhookDeliveryQuery OfOrganizations(OrganizationFilter filter);

    IWebhookDeliveryQuery ByPublicId(string id);
    IWebhookDeliveryQuery BySubscriptionId(Guid subscriptionId);
    IWebhookDeliveryQuery ByStatus(WebhookDeliveryStatus status);
    IWebhookDeliveryQuery ByEventType(string eventType);
}
