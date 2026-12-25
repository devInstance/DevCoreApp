using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.Notifications;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Common.Model;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.Notifications;

[BlazorService]
public class NotificationService : BaseService, INotificationService
{
    private readonly IScopeLog log;
    private readonly UserManager<ApplicationUser> UserManager;
    private readonly IBackgroundWorker BackgroundWorker;
    private readonly INotificationHubService NotificationHub;
    private readonly IOperationContext OperationContext;

    public NotificationService(IScopeManager logManager,
                               ITimeProvider timeProvider,
                              IQueryRepositoryFactory repositoryFactory,
                               IAuthorizationContext authorizationContext,
                               UserManager<ApplicationUser> userManager,
                               IBackgroundWorker backgroundWorker,
                               INotificationHubService notificationHub,
                               IOperationContext operationContext)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        UserManager = userManager;
        BackgroundWorker = backgroundWorker;
        NotificationHub = notificationHub;
        OperationContext = operationContext;
    }

    public async Task<ServiceActionResult<NotificationItem>> SendAsync(
        Guid userProfileId, NotificationType type, string title, string message,
        string? linkUrl = null, string? groupKey = null, string? category = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();

        var userProfile = await repo.GetUserProfilesQuery(null)
            .Select()
            .FirstOrDefaultAsync(u => u.Id == userProfileId);

        if (userProfile == null)
        {
            throw new RecordNotFoundException("User profile not found.");
        }

        bool inAppEnabled = true;
        bool emailEnabled = false;

        // The recipient's own rows can be in an organization the sender does not see, so these two reads
        // (preferences and unread count) are in system scope, always narrowed to the recipient.
        await using var recipientRepo = RepositoryFactory.CreateSystem();

        if (!string.IsNullOrEmpty(category))
        {
            var preference = await recipientRepo.GetUserNotificationPreferenceQuery(null)
                .ByUserProfileId(userProfileId)
                .ByCategory(category)
                .Select()
                .FirstOrDefaultAsync();

            if (preference != null)
            {
                inAppEnabled = preference.InAppEnabled;
                emailEnabled = preference.EmailEnabled;
            }
            else
            {
                // No preference record — defaults: in-app on, email on
                emailEnabled = true;
            }
        }

        NotificationItem notificationItem = null;

        if (inAppEnabled)
        {
            var organizationId = await GetUserPrimaryOrganizationIdAsync(userProfile);

            var notificationQuery = repo.GetNotificationQuery(null);
            var notification = notificationQuery.CreateNew();
            notification.UserProfileId = userProfileId;
            notification.OrganizationId = organizationId;
            notification.Type = type;
            notification.Title = title;
            notification.Message = message;
            notification.LinkUrl = linkUrl;
            notification.GroupKey = groupKey;
            notification.IsRead = false;

            await notificationQuery.AddAsync(notification);

            notificationItem = notification.ToView();

            await NotificationHub.SendNotificationAsync(
                userProfile.ApplicationUserId, notificationItem);

            var unreadCount = await recipientRepo.GetNotificationQuery(null)
                .ByUserProfileId(userProfileId)
                .ByIsRead(false)
                .Select()
                .CountAsync();

            await NotificationHub.SendUnreadCountAsync(
                userProfile.ApplicationUserId, unreadCount);
        }

        if (emailEnabled && !string.IsNullOrEmpty(userProfile.Email))
        {
            await QueueNotificationEmailAsync(userProfile, title, message);
        }

        l.I($"Notification sent to user {userProfileId}: {title}");
        return ServiceActionResult<NotificationItem>.OK(notificationItem);
    }

    public async Task<ServiceActionResult<int>> SendToRoleAsync(
        string roleName, NotificationType type, string title, string message,
        string? linkUrl = null, string? groupKey = null, string? category = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();

        var usersInRole = await UserManager.GetUsersInRoleAsync(roleName);
        int sentCount = 0;

        foreach (var appUser in usersInRole)
        {
            var userProfile = await repo.GetUserProfilesQuery(null)
                .ByApplicationUserId(appUser.Id)
                .Select()
                .FirstOrDefaultAsync();

            if (userProfile != null)
            {
                await SendAsync(userProfile.Id, type, title, message, linkUrl, groupKey, category);
                sentCount++;
            }
        }

        l.I($"Notification sent to {sentCount} user(s) in role '{roleName}': {title}");
        return ServiceActionResult<int>.OK(sentCount);
    }

    public async Task<ServiceActionResult<int>> SendToOrganizationAsync(
        Guid organizationId, NotificationType type, string title, string message,
        string? linkUrl = null, string? groupKey = null, string? category = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();

        var userProfiles = await repo.GetUserProfilesQuery(null)
            .ByOrganizationId(organizationId)
            .Select()
            .ToListAsync();

        int sentCount = 0;

        foreach (var userProfile in userProfiles)
        {
            await SendAsync(userProfile.Id, type, title, message, linkUrl, groupKey, category);
            sentCount++;
        }

        l.I($"Notification sent to {sentCount} user(s) in organization {organizationId}: {title}");
        return ServiceActionResult<int>.OK(sentCount);
    }

    public async Task<ServiceActionResult<NotificationItem>> MarkAsReadAsync(string notificationId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();

        var query = repo.GetNotificationQuery(AuthorizationContext.CurrentProfile);
        var notification = await query
            .ByPublicId(notificationId)
            .Select()
            .FirstOrDefaultAsync();

        // The query is organization-scoped, not owner-scoped: without this a user could mark a
        // colleague's notification as read. Answer 404 so ids of others' notifications are not confirmed.
        if (notification == null || notification.UserProfileId != AuthorizationContext.CurrentProfile?.Id)
        {
            throw new RecordNotFoundException("Notification not found.");
        }

        notification.IsRead = true;
        notification.ReadAt = TimeProvider.CurrentTime;
        await query.UpdateAsync(notification);

        var userProfile = await repo.GetUserProfilesQuery(null)
            .Select()
            .FirstOrDefaultAsync(u => u.Id == notification.UserProfileId);

        if (userProfile != null)
        {
            var unreadCount = await repo.GetNotificationQuery(null)
                .ByUserProfileId(notification.UserProfileId)
                .ByIsRead(false)
                .Select()
                .CountAsync();

            await NotificationHub.SendUnreadCountAsync(
                userProfile.ApplicationUserId, unreadCount);
        }

        l.I($"Notification {notificationId} marked as read.");
        return ServiceActionResult<NotificationItem>.OK(notification.ToView());
    }

    public async Task<ServiceActionResult<int>> MarkAllReadAsync(Guid userProfileId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();

        var unreadNotifications = await repo.GetNotificationQuery(null)
            .ByUserProfileId(userProfileId)
            .ByIsRead(false)
            .Select()
            .ToListAsync();

        var now = TimeProvider.CurrentTime;
        foreach (var notification in unreadNotifications)
        {
            notification.IsRead = true;
            notification.ReadAt = now;
            var updateQuery = repo.GetNotificationQuery(null);
            await updateQuery.UpdateAsync(notification);
        }

        var userProfile = await repo.GetUserProfilesQuery(null)
            .Select()
            .FirstOrDefaultAsync(u => u.Id == userProfileId);

        if (userProfile != null)
        {
            await NotificationHub.SendUnreadCountAsync(
                userProfile.ApplicationUserId, 0);
        }

        l.I($"Marked {unreadNotifications.Count} notification(s) as read for user {userProfileId}.");
        return ServiceActionResult<int>.OK(unreadNotifications.Count);
    }

    public async Task<ServiceActionResult<int>> GetUnreadCountAsync(Guid userProfileId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();

        var count = await repo.GetNotificationQuery(null)
            .ByUserProfileId(userProfileId)
            .ByIsRead(false)
            .Select()
            .CountAsync();

        return ServiceActionResult<int>.OK(count);
    }

    public Task<ServiceActionResult<PagedList<NotificationItem>>> GetMyNotificationsAsync(int? page = null, int? pageSize = null)
        => GetNotificationsAsync(CurrentProfileId, page, pageSize);

    public Task<ServiceActionResult<int>> GetMyUnreadCountAsync()
        => GetUnreadCountAsync(CurrentProfileId);

    public Task<ServiceActionResult<int>> MarkAllMyReadAsync()
        => MarkAllReadAsync(CurrentProfileId);

    private Guid CurrentProfileId => AuthorizationContext.CurrentProfile?.Id
        ?? throw new UnauthorizedException("No user profile for the current user.");

    public async Task<ServiceActionResult<PagedList<NotificationItem>>> GetNotificationsAsync(
        Guid userProfileId, int? page = null, int? pageSize = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();

        var query = repo.GetNotificationQuery(null)
            .ByUserProfileId(userProfileId)
            .SortBy("createdate", false);

        var totalCount = await query.Clone().Select().CountAsync();
        var notifications = await query.Paginate(pageSize, page).Select().ToListAsync();

        var items = notifications.Select(n => n.ToView()).ToArray();
        var modelList = PagedList.Create(items, totalCount, pageSize, page);

        return ServiceActionResult<PagedList<NotificationItem>>.OK(modelList);
    }

    private async Task<Guid> GetUserPrimaryOrganizationIdAsync(UserProfile userProfile)
    {
        var appUser = await UserManager.FindByIdAsync(userProfile.ApplicationUserId.ToString());
        if (appUser?.PrimaryOrganizationId != null)
        {
            return appUser.PrimaryOrganizationId.Value;
        }
        return Guid.Empty;
    }

    private async Task QueueNotificationEmailAsync(UserProfile userProfile, string subject, string body)
    {
        var emailRequest = new EmailRequest
        {
            From = new EmailAddress { Address = "notifications@system.local", Name = "Notifications" },
            To = new List<EmailAddress>
            {
                new EmailAddress
                {
                    Address = userProfile.Email,
                    Name = $"{userProfile.FirstName} {userProfile.LastName}".Trim()
                }
            },
            Subject = subject,
            IsHtml = false,
            Content = body,
            TemplateName = "Notification"
        };

        await BackgroundWorker.SubmitAsync(new BackgroundRequestItem
        {
            RequestType = BackgroundRequestType.SendEmail,
            Content = emailRequest,
            OrganizationId = OperationContext.PrimaryOrganizationId
        });
    }
}
