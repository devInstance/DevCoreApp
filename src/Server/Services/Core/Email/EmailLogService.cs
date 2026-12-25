using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Shared.Model.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Common.Model;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions;
using DevInstance.WebServiceToolkit.Exceptions;
using DevInstance.WebServiceToolkit.Tools;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.Email;

[BlazorService]
public class EmailLogService : BaseService, IEmailLogService
{
    private IBackgroundWorker BackgroundWorker { get; }

    private readonly IAdminScope _adminScope;

    private IScopeLog log;

    public EmailLogService(IScopeManager logManager,
                           ITimeProvider timeProvider,
                              IQueryRepositoryFactory repositoryFactory,
                           IAuthorizationContext authorizationContext,
                           IBackgroundWorker backgroundWorker,
                           IAdminScope adminScope)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        _adminScope = adminScope;
        BackgroundWorker = backgroundWorker;
    }

    public async Task<ServiceActionResult<PagedList<EmailLogItem>>> GetAllAsync(
        int? top, int? page, string? sortField = null, bool? isAsc = null,
        string? search = null, int? status = null, string? templateName = null,
        DateTime? startDate = null, DateTime? endDate = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetEmailLogQuery(AuthorizationContext.CurrentProfile)
            .OfOrganizations(await _adminScope.GetFilterAsync());

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Search(search);
        }

        if (status.HasValue && Enum.IsDefined(typeof(EmailLogStatus), status.Value))
        {
            query = query.ByStatus((EmailLogStatus)status.Value);
        }

        if (!string.IsNullOrEmpty(templateName))
        {
            query = query.ByTemplateName(templateName);
        }

        if (startDate.HasValue || endDate.HasValue)
        {
            query = query.ByDateRange(startDate, endDate);
        }

        query = !string.IsNullOrEmpty(sortField)
            ? query.SortBy(sortField, isAsc ?? true)
            : query.SortBy("scheduleddate", false);

        var totalCount = await query.Clone().Select().CountAsync();
        var emailLogs = await query.Paginate(top, page).Select().ToListAsync();

        var isSystemAdministrator = await _adminScope.IsSystemAdministratorAsync();
        var items = emailLogs.Select(e => ToView(e, isSystemAdministrator)).ToArray();

        string[] sortBy = !string.IsNullOrEmpty(sortField)
            ? new[] { (isAsc == false ? "-" : "") + sortField }
            : null;

        var modelList = PagedList.Create(items, totalCount, top, page, sortBy, search);
        return ServiceActionResult<PagedList<EmailLogItem>>.OK(modelList);
    }

    public Task<ServiceActionResult<PagedList<EmailLogItem>>> GetListAsync(int? top, int? page, string[] sortBy, string search)
    {
        string sortField = null;
        bool? isAsc = null;
        if (sortBy != null && sortBy.Length > 0)
        {
            var first = sortBy[0];
            isAsc = !first.StartsWith("-");
            sortField = isAsc == true ? first : first.Substring(1);
        }
        return GetAllAsync(top, page, sortField, isAsc, search);
    }

    public async Task<ServiceActionResult<EmailLogItem>> GetAsync(string publicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var emailLog = await repo.GetEmailLogQuery(AuthorizationContext.CurrentProfile)
            .ByPublicId(publicId)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select()
            .FirstOrDefaultAsync();

        if (emailLog == null)
        {
            throw new RecordNotFoundException("Email log entry not found.");
        }

        return ServiceActionResult<EmailLogItem>.OK(ToView(emailLog, await _adminScope.IsSystemAdministratorAsync()));
    }

    /// <summary>
    /// Whoever opens an invitation or password-reset link gets the account, and an administrator may see the
    /// mail of users with more access than their own. So only a system administrator reads the text.
    /// </summary>
    private static EmailLogItem ToView(EmailLog emailLog, bool isSystemAdministrator)
    {
        var item = emailLog.ToView();
        if (!isSystemAdministrator && EmailTemplateName.GivesAccountAccess(emailLog.TemplateName))
        {
            item.IsHtml = false;
            item.Content = "Not shown: this email contains a link or code that gives access to the account.";
        }
        return item;
    }

    public Task<ServiceActionResult<EmailLogItem>> AddAsync(EmailLogItem item)
    {
        throw new NotImplementedException("Email log entries are created automatically by the system.");
    }

    public Task<ServiceActionResult<EmailLogItem>> UpdateAsync(string id, EmailLogItem item)
    {
        throw new NotImplementedException("Email log entries cannot be updated directly.");
    }

    public async Task<ServiceActionResult<EmailLogItem>> DeleteAsync(string publicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetEmailLogQuery(AuthorizationContext.CurrentProfile);
        var emailLog = await query.ByPublicId(publicId)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select().FirstOrDefaultAsync();

        if (emailLog == null)
        {
            throw new RecordNotFoundException("Email log entry not found.");
        }

        var view = ToView(emailLog, await _adminScope.IsSystemAdministratorAsync());
        await query.RemoveAsync(emailLog);
        l.I($"Email log entry {publicId} deleted.");

        return ServiceActionResult<EmailLogItem>.OK(view);
    }

    public async Task<ServiceActionResult<bool>> DeleteMultipleAsync(List<string> publicIds)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var filter = await _adminScope.GetFilterAsync();
        foreach (var publicId in publicIds)
        {
            var query = repo.GetEmailLogQuery(AuthorizationContext.CurrentProfile);
            var emailLog = await query.ByPublicId(publicId).OfOrganizations(filter).Select().FirstOrDefaultAsync();

            if (emailLog != null)
            {
                await query.RemoveAsync(emailLog);
            }
        }

        l.I($"Deleted {publicIds.Count} email log entries.");
        return ServiceActionResult<bool>.OK(true);
    }

    public async Task<ServiceActionResult<bool>> ResendAsync(string publicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetEmailLogQuery(AuthorizationContext.CurrentProfile);
        var emailLog = await query.ByPublicId(publicId)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .Select().FirstOrDefaultAsync();

        if (emailLog == null)
        {
            throw new RecordNotFoundException("Email log entry not found.");
        }

        emailLog.Status = EmailLogStatus.Queued;
        emailLog.ErrorMessage = null;
        emailLog.SentDate = null;
        emailLog.ScheduledDate = TimeProvider.CurrentTime;
        await query.UpdateAsync(emailLog);

        var emailRequest = new EmailRequest
        {
            From = new EmailAddress { Address = emailLog.FromAddress, Name = emailLog.FromName },
            To = new List<EmailAddress>
            {
                new EmailAddress { Address = emailLog.ToAddress, Name = emailLog.ToName }
            },
            Subject = emailLog.Subject,
            IsHtml = emailLog.IsHtml,
            Content = emailLog.Content,
            EmailLogId = emailLog.PublicId,
            TemplateName = emailLog.TemplateName
        };

        BackgroundWorker.Submit(new BackgroundRequestItem
        {
            RequestType = BackgroundRequestType.SendEmail,
            Content = emailRequest,
            OrganizationId = emailLog.OrganizationId
        });

        l.I($"Email log entry {publicId} re-queued for sending.");
        return ServiceActionResult<bool>.OK(true);
    }

    public async Task<ServiceActionResult<int>> ResendAllFailedAsync(
        int? status = null, DateTime? startDate = null, DateTime? endDate = null, string? search = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetEmailLogQuery(AuthorizationContext.CurrentProfile)
            .OfOrganizations(await _adminScope.GetFilterAsync())
            .ByStatus(EmailLogStatus.Failed);

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Search(search);
        }

        if (startDate.HasValue || endDate.HasValue)
        {
            query = query.ByDateRange(startDate, endDate);
        }

        var failedEmails = await query.Select().ToListAsync();
        var count = 0;

        foreach (var emailLog in failedEmails)
        {
            emailLog.Status = EmailLogStatus.Queued;
            emailLog.ErrorMessage = null;
            emailLog.SentDate = null;
            emailLog.ScheduledDate = TimeProvider.CurrentTime;

            var updateQuery = repo.GetEmailLogQuery(AuthorizationContext.CurrentProfile);
            await updateQuery.UpdateAsync(emailLog);

            var emailRequest = new EmailRequest
            {
                From = new EmailAddress { Address = emailLog.FromAddress, Name = emailLog.FromName },
                To = new List<EmailAddress>
                {
                    new EmailAddress { Address = emailLog.ToAddress, Name = emailLog.ToName }
                },
                Subject = emailLog.Subject,
                IsHtml = emailLog.IsHtml,
                Content = emailLog.Content,
                EmailLogId = emailLog.PublicId,
                TemplateName = emailLog.TemplateName
            };

            BackgroundWorker.Submit(new BackgroundRequestItem
            {
                RequestType = BackgroundRequestType.SendEmail,
                Content = emailRequest,
                OrganizationId = emailLog.OrganizationId
            });

            count++;
        }

        l.I($"Re-queued {count} failed email(s) for sending.");
        return ServiceActionResult<int>.OK(count);
    }
}
