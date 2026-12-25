using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Shared.Model.Core.BackgroundTasks;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Common.Model;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.BackgroundTasks;

[BlazorService]
public class JobDashboardService : BaseService, IJobDashboardService
{
    private IScopeLog log;
    private readonly IAdminScope _adminScope;

    public JobDashboardService(IScopeManager logManager,
                               ITimeProvider timeProvider,
                              IQueryRepositoryFactory repositoryFactory,
                               IAuthorizationContext authorizationContext,
                               IAdminScope adminScope)
        : base(logManager, timeProvider, repositoryFactory, authorizationContext)
    {
        log = logManager.CreateLogger(this);
        _adminScope = adminScope;
    }

    public async Task<ServiceActionResult<PagedList<BackgroundTaskItem>>> GetAllAsync(
        int? top, int? page, string? sortField = null, bool? isAsc = null,
        string? search = null, int? status = null, string? taskType = null,
        DateTime? startDate = null, DateTime? endDate = null)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetBackgroundTaskQuery(AuthorizationContext.CurrentProfile);

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Search(search);
        }

        if (status.HasValue && Enum.IsDefined(typeof(BackgroundTaskStatus), status.Value))
        {
            query = query.ByStatus((BackgroundTaskStatus)status.Value);
        }

        if (!string.IsNullOrEmpty(taskType))
        {
            query = query.ByTaskType(taskType);
        }

        if (startDate.HasValue || endDate.HasValue)
        {
            query = query.ByDateRange(startDate, endDate);
        }

        query = !string.IsNullOrEmpty(sortField)
            ? query.SortBy(sortField, isAsc ?? true)
            : query.SortBy("scheduledat", false);

        var totalCount = await query.Clone().Select().CountAsync();
        var tasks = await query.Paginate(top, page).Select()
            .Include(bt => bt.CreatedBy)
            .ToListAsync();

        var items = tasks.Select(t => t.ToView()).ToArray();

        // The payload of an email task is the whole message, including a password-reset or invitation link.
        if (!await _adminScope.IsSystemAdministratorAsync())
        {
            foreach (var item in items.Where(i => i.TaskType == BackgroundTaskTypes.SendEmail))
                item.Payload = string.Empty;
        }

        string[]? sortBy = !string.IsNullOrEmpty(sortField)
            ? new[] { (isAsc == false ? "-" : "") + sortField }
            : null;

        var modelList = PagedList.Create(items, totalCount, top, page, sortBy, search);
        return ServiceActionResult<PagedList<BackgroundTaskItem>>.OK(modelList);
    }

    public async Task<ServiceActionResult<List<BackgroundTaskLogItem>>> GetJobLogsAsync(string jobPublicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var task = await repo.GetBackgroundTaskQuery(AuthorizationContext.CurrentProfile)
            .ByPublicId(jobPublicId)
            .Select()
            .FirstOrDefaultAsync();

        if (task == null)
        {
            throw new RecordNotFoundException("Background task not found.");
        }

        var logs = await repo.GetBackgroundTaskLogQuery(AuthorizationContext.CurrentProfile)
            .ByBackgroundTaskId(task.Id)
            .SortBy("startedat", false)
            .Select()
            .ToListAsync();

        var items = logs.Select(lg => lg.ToView()).ToList();
        return ServiceActionResult<List<BackgroundTaskLogItem>>.OK(items);
    }

    public async Task<ServiceActionResult<bool>> CancelJobAsync(string jobPublicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetBackgroundTaskQuery(AuthorizationContext.CurrentProfile);
        var task = await query.ByPublicId(jobPublicId).Select().FirstOrDefaultAsync();

        if (task == null)
        {
            throw new RecordNotFoundException("Background task not found.");
        }

        if (task.Status != BackgroundTaskStatus.Queued)
        {
            throw new BadRequestException("Only queued tasks can be cancelled.");
        }

        task.Status = BackgroundTaskStatus.Failed;
        task.ErrorMessage = "Cancelled by user";
        task.CompletedAt = TimeProvider.CurrentTime;
        await query.UpdateAsync(task);

        l.I($"Background task {jobPublicId} cancelled by user.");
        return ServiceActionResult<bool>.OK(true);
    }

    public async Task<ServiceActionResult<bool>> RetryJobAsync(string jobPublicId)
    {
        using var l = log.TraceScope();

        await using var repo = RepositoryFactory.Create();
        var query = repo.GetBackgroundTaskQuery(AuthorizationContext.CurrentProfile);
        var task = await query.ByPublicId(jobPublicId)
            .Select()
            .FirstOrDefaultAsync();

        if (task == null)
        {
            throw new RecordNotFoundException("Background task not found.");
        }

        if (task.Status != BackgroundTaskStatus.Failed)
        {
            throw new BadRequestException("Only failed tasks can be retried.");
        }

        var newQuery = repo.GetBackgroundTaskQuery(AuthorizationContext.CurrentProfile);
        var newTask = newQuery.CreateNew();
        newTask.TaskType = task.TaskType;
        newTask.Payload = task.Payload;
        newTask.Priority = task.Priority;
        newTask.MaxRetries = task.MaxRetries;
        newTask.ResultReference = task.ResultReference;
        newTask.OrganizationId = task.OrganizationId;
        newTask.CreatedById = task.CreatedById;
        newTask.Status = BackgroundTaskStatus.Queued;
        newTask.ScheduledAt = TimeProvider.CurrentTime;
        await newQuery.AddAsync(newTask);

        l.I($"Background task {jobPublicId} retried. New task: {newTask.PublicId}.");
        return ServiceActionResult<bool>.OK(true);
    }
}
