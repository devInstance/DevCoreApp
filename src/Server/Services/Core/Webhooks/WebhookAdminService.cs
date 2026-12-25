using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Shared.Model.Core.Webhooks;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Common.Model;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.Webhooks;

[BlazorService]
public class WebhookAdminService : BaseService, IWebhookAdminService
{
    private IScopeLog log;
    private readonly IAdminScope _adminScope;

    public WebhookAdminService(IScopeManager logManager,
                                ITimeProvider timeProvider,
                              IQueryRepositoryFactory repositoryFactory,
                                IAuthorizationContext authorizationContext,
                                IAdminScope adminScope)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        _adminScope = adminScope;
    }

    public async Task<ServiceActionResult<PagedList<WebhookSubscriptionItem>>> GetSubscriptionsAsync(
        int top, int page, string[]? sortBy = null, string? search = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetWebhookSubscriptionQuery(AuthorizationContext.CurrentProfile)
            .OfOrganizations(await _adminScope.GetFilterAsync());

        if (!string.IsNullOrEmpty(search))
            query = query.Search(search);

        var sortField = sortBy?.FirstOrDefault()?.TrimStart('-');
        var isAsc = sortBy?.FirstOrDefault()?.StartsWith("-") != true;

        query = !string.IsNullOrEmpty(sortField)
            ? query.SortBy(sortField, isAsc)
            : query.SortBy("createdate", false);

        var totalCount = await query.Clone().Select().CountAsync();
        var subscriptions = await query.Paginate(top, page).Select()
            .Include(ws => ws.CreatedBy)
            .Include(ws => ws.Organization)
            .ToListAsync();

        var items = subscriptions.Select(ws => ws.ToView()).ToArray();

        var modelList = PagedList.Create(items, totalCount, top, page, sortBy, search);
        return ServiceActionResult<PagedList<WebhookSubscriptionItem>>.OK(modelList);
    }

    public async Task<ServiceActionResult<WebhookSubscriptionItem>> GetSubscriptionAsync(string id)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var subscription = await repo.GetWebhookSubscriptionQuery(AuthorizationContext.CurrentProfile)
            .ByPublicId(id)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select()
            .Include(ws => ws.CreatedBy)
            .Include(ws => ws.Organization)
            .FirstOrDefaultAsync();

        if (subscription == null)
            throw new RecordNotFoundException("Webhook subscription not found.");

        return ServiceActionResult<WebhookSubscriptionItem>.OK(subscription.ToViewWithSecret());
    }

    public async Task<ServiceActionResult<WebhookSubscriptionItem>> CreateSubscriptionAsync(WebhookSubscriptionItem item)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetWebhookSubscriptionQuery(AuthorizationContext.CurrentProfile);
        var subscription = query.CreateNew();
        subscription.ToRecord(item);
        subscription.OrganizationId = await _adminScope.ResolveOrganizationIdAsync(item.OrganizationId);
        subscription.Secret = GenerateSecret();
        subscription.CreatedById = AuthorizationContext.CurrentProfile.Id;

        await query.AddAsync(subscription);
        l.I($"Webhook subscription created: {subscription.EventType} -> {subscription.Url}");

        var created = await LoadSubscriptionAsync(repo, subscription.PublicId);
        return ServiceActionResult<WebhookSubscriptionItem>.OK(created.ToViewWithSecret());
    }

    public async Task<ServiceActionResult<WebhookSubscriptionItem>> UpdateSubscriptionAsync(string id, WebhookSubscriptionItem item)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetWebhookSubscriptionQuery(AuthorizationContext.CurrentProfile);
        var subscription = await query.ByPublicId(id)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select().FirstOrDefaultAsync();

        if (subscription == null)
            throw new RecordNotFoundException("Webhook subscription not found.");

        subscription.ToRecord(item);
        subscription.OrganizationId = await _adminScope.ResolveOrganizationIdAsync(item.OrganizationId, subscription.OrganizationId);
        await query.UpdateAsync(subscription);
        l.I($"Webhook subscription updated: {subscription.EventType} -> {subscription.Url}");

        var updated = await LoadSubscriptionAsync(repo, subscription.PublicId);
        return ServiceActionResult<WebhookSubscriptionItem>.OK(updated.ToViewWithSecret());
    }

    public async Task<ServiceActionResult<bool>> DeleteSubscriptionAsync(string id)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetWebhookSubscriptionQuery(AuthorizationContext.CurrentProfile);
        var subscription = await query.ByPublicId(id)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select().FirstOrDefaultAsync();

        if (subscription == null)
            throw new RecordNotFoundException("Webhook subscription not found.");

        await query.RemoveAsync(subscription);
        l.I($"Webhook subscription deleted: {subscription.EventType} -> {subscription.Url}");

        return ServiceActionResult<bool>.OK(true);
    }

    public async Task<ServiceActionResult<PagedList<WebhookDeliveryItem>>> GetDeliveriesAsync(
        int top, int page, string? subscriptionId = null, string[]? sortBy = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var filter = await _adminScope.GetFilterAsync();
        var query = repo.GetWebhookDeliveryQuery(AuthorizationContext.CurrentProfile).OfOrganizations(filter);

        if (!string.IsNullOrEmpty(subscriptionId))
        {
            var subscription = await repo.GetWebhookSubscriptionQuery(AuthorizationContext.CurrentProfile)
                .ByPublicId(subscriptionId).OfOrganizations(filter).Select().FirstOrDefaultAsync();

            if (subscription == null)
                throw new RecordNotFoundException("Webhook subscription not found.");

            query = query.BySubscriptionId(subscription.Id);
        }

        var sortField = sortBy?.FirstOrDefault()?.TrimStart('-');
        var isAsc = sortBy?.FirstOrDefault()?.StartsWith("-") != true;

        query = !string.IsNullOrEmpty(sortField)
            ? query.SortBy(sortField, isAsc)
            : query.SortBy("createdate", false);

        var totalCount = await query.Clone().Select().CountAsync();
        var deliveries = await query.Paginate(top, page).Select()
            .Include(wd => wd.Subscription)
            .ToListAsync();

        var items = deliveries.Select(wd => wd.ToView()).ToArray();

        var modelList = PagedList.Create(items, totalCount, top, page, sortBy, null);
        return ServiceActionResult<PagedList<WebhookDeliveryItem>>.OK(modelList);
    }

    private static string GenerateSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes);
    }

    private async Task<Database.Core.Models.Webhooks.WebhookSubscription> LoadSubscriptionAsync(IQueryRepository repo, string publicId)
    {
        var subscription = await repo.GetWebhookSubscriptionQuery(AuthorizationContext.CurrentProfile)
            .ByPublicId(publicId)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select()
            .Include(ws => ws.CreatedBy)
            .Include(ws => ws.Organization)
            .FirstAsync();

        return subscription;
    }
}
