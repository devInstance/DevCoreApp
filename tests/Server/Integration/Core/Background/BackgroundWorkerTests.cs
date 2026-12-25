using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Core.Models.BackgroundTasks;
using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Background;

/// <summary>
/// Submissions reach the database: a task needs an organization and may have no user, which only the
/// real foreign keys can prove.
/// </summary>
public class BackgroundWorkerTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;

    public BackgroundWorkerTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static BackgroundRequestItem Mail(string to, Guid? organizationId = null) => new()
    {
        RequestType = BackgroundRequestType.SendEmail,
        OrganizationId = organizationId,
        Content = new EmailRequest
        {
            From = new EmailAddress { Name = "App", Address = "noreply@example.test" },
            To = [new EmailAddress { Name = to, Address = to }],
            Subject = "Reset your password",
            Content = "<a href=\"https://example.test/reset\">reset</a>",
            IsHtml = true,
            TemplateName = "PasswordResetLink",
        },
    };

    private async Task<Guid> SubmitAsync(BackgroundRequestItem item)
    {
        await using var services = _pg.CreateServices();
        var enqueued = Guid.Empty;
        var taskWorker = new Mock<IBackgroundTaskWorker>();
        taskWorker.Setup(w => w.Enqueue(It.IsAny<Guid>())).Callback<Guid>(id => enqueued = id);
        await new BackgroundWorker(services.GetRequiredService<IServiceScopeFactory>(), taskWorker.Object, new IScopeManagerMock())
            .SubmitAsync(item);
        return enqueued;
    }

    [Fact]
    public async Task Mail_sent_before_sign_in_goes_to_the_root_organization()
    {
        var taskId = await SubmitAsync(Mail("reset@example.test"));

        await using var db = _pg.CreateContext();
        var task = await db.BackgroundTasks.SingleAsync(t => t.Id == taskId, TestContext.Current.CancellationToken);
        Assert.Equal(_pg.RootOrganizationId, task.OrganizationId);
        Assert.Null(task.CreatedById);
        Assert.Equal(BackgroundTaskStatus.Queued, task.Status);
        var log = await db.EmailLogs.SingleAsync(e => e.ToAddress == "reset@example.test", TestContext.Current.CancellationToken);
        Assert.Equal($"EmailLog:{log.PublicId}", task.ResultReference);
    }

    [Fact]
    public async Task A_task_keeps_the_submitters_organization()
    {
        Guid childId;
        await using (var db = _pg.CreateContext())
        {
            var root = await db.Organizations.SingleAsync(o => o.Id == _pg.RootOrganizationId, TestContext.Current.CancellationToken);
            var child = new Organization
            {
                Id = Guid.NewGuid(), PublicId = "bgw-child", Name = "Child", Code = "BGWCHILD", Type = root.Type,
                ParentId = root.Id, Level = 1, Path = root.Path + "bgw-child/",
                CreateDate = DateTime.UtcNow, UpdateDate = DateTime.UtcNow,
            };
            db.Organizations.Add(child);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            childId = child.Id;
        }

        var taskId = await SubmitAsync(Mail("child@example.test", childId));

        await using var check = _pg.CreateSystemContext();
        Assert.Equal(childId, (await check.BackgroundTasks.SingleAsync(t => t.Id == taskId, TestContext.Current.CancellationToken)).OrganizationId);
    }

    [Fact]
    public async Task Tasks_of_two_organizations_both_run_and_each_handler_sees_only_its_own()
    {
        var ct = TestContext.Current.CancellationToken;
        var world = await TwoOrganizations.CreateAsync(_pg);
        var seen = new System.Collections.Concurrent.ConcurrentDictionary<Guid, List<Guid>>();
        await using var services = _pg.CreateServices();
        var handler = new Handler("Test.TwoOrganizations", async sp =>
        {
            var operation = sp.GetRequiredService<IOperationContext>();
            await using var repo = sp.GetRequiredService<IQueryRepositoryFactory>().Create();
            seen[operation.PrimaryOrganizationId!.Value] = await repo.GetBackgroundTaskQuery(null!).Select().Select(t => t.OrganizationId).ToListAsync(ct);
        });
        var worker = new BackgroundTaskWorker(services.GetRequiredService<IServiceScopeFactory>(), new IScopeManagerMock(),
            Options.Create(new BackgroundTaskSettings { PollingIntervalSeconds = 1 }), [handler]);
        // Queued by another process: this worker is never told, so it must find them by polling.
        var submitter = new BackgroundWorker(services.GetRequiredService<IServiceScopeFactory>(), Mock.Of<IBackgroundTaskWorker>(), new IScopeManagerMock());
        foreach (var organization in new[] { world.A, world.B })
        {
            await submitter.SubmitAsync(new BackgroundRequestItem
            {
                RequestType = BackgroundRequestType.Custom, TaskType = handler.TaskType, Content = "x", OrganizationId = organization
            });
        }

        await RunUntilAsync(worker, async db =>
            await db.BackgroundTasks.CountAsync(t => t.TaskType == handler.TaskType && t.Status == BackgroundTaskStatus.Completed, ct) == 2);

        Assert.Equal([world.A], seen[world.A]);
        Assert.Equal([world.B], seen[world.B]);
    }

    [Fact]
    public async Task A_task_left_running_by_a_stopped_process_is_recovered_in_any_organization()
    {
        var ct = TestContext.Current.CancellationToken;
        var world = await TwoOrganizations.CreateAsync(_pg);
        await using (var db = _pg.CreateContext())
        {
            db.BackgroundTasks.Add(new BackgroundTask
            {
                Id = Guid.NewGuid(), PublicId = "stale-" + Guid.NewGuid().ToString("N")[..8], TaskType = "Test.Stale", Payload = "{}", MaxRetries = 3,
                Status = BackgroundTaskStatus.Running, StartedAt = DateTime.UtcNow.AddDays(-1), ScheduledAt = DateTime.UtcNow.AddDays(-1),
                CreateDate = DateTime.UtcNow.AddDays(-1), UpdateDate = DateTime.UtcNow.AddDays(-1), OrganizationId = world.B
            });
            await db.SaveChangesAsync(ct);
        }
        await using var services = _pg.CreateServices();
        var worker = new BackgroundTaskWorker(services.GetRequiredService<IServiceScopeFactory>(), new IScopeManagerMock(),
            Options.Create(new BackgroundTaskSettings { PollingIntervalSeconds = 1 }), [new Handler("Test.Stale", _ => Task.CompletedTask)]);

        await RunUntilAsync(worker, async db =>
            await db.BackgroundTasks.AnyAsync(t => t.TaskType == "Test.Stale" && t.Status == BackgroundTaskStatus.Completed, ct));
    }

    /// <summary>Runs the real worker until the database shows the result; fails after ten seconds.</summary>
    private async Task RunUntilAsync(BackgroundTaskWorker worker, Func<ApplicationDbContext, Task<bool>> done)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var running = worker.ExecuteAsync(stop.Token);
        var finished = false;
        for (var i = 0; i < 100 && !finished; i++)
        {
            await Task.Delay(100, stop.Token);
            await using var db = _pg.CreateSystemContext();
            finished = await done(db);
        }
        await stop.CancelAsync();
        try { await running; } catch (OperationCanceledException) { }
        Assert.True(finished, "The worker did not finish the tasks in time.");
    }

    private sealed class Handler(string type, Func<IServiceProvider, Task> run) : IBackgroundTaskHandler
    {
        public string TaskType => type;
        public Task HandleAsync(string payload, IServiceProvider scopedProvider, CancellationToken cancellationToken) => run(scopedProvider);
    }

    /// <summary>Submits a custom task and runs the real worker until the task leaves Queued and Running, or was tried once.</summary>
    private async Task<BackgroundTask> RunAsync(string type, Func<IServiceProvider, Task> run)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = _pg.CreateServices();
        var worker = new BackgroundTaskWorker(services.GetRequiredService<IServiceScopeFactory>(), new IScopeManagerMock(),
            Options.Create(new BackgroundTaskSettings { PollingIntervalSeconds = 1 }), [new Handler(type, run)]);
        await new BackgroundWorker(services.GetRequiredService<IServiceScopeFactory>(), worker, new IScopeManagerMock())
            .SubmitAsync(new BackgroundRequestItem
            {
                RequestType = BackgroundRequestType.Custom, TaskType = type, MaxRetries = 2,
                ResultReference = "Thing:1", Content = "x", OrganizationId = _pg.RootOrganizationId,
            });

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var running = worker.ExecuteAsync(stop.Token);
        BackgroundTask task = null!;
        for (var i = 0; i < 50; i++)
        {
            await Task.Delay(100, ct);
            await using var db = _pg.CreateContext();
            task = await db.BackgroundTasks.SingleAsync(t => t.TaskType == type, ct);
            if (task.Status is BackgroundTaskStatus.Completed or BackgroundTaskStatus.Failed || task.RetryCount > 0)
                break;
        }
        await stop.CancelAsync();
        try { await running; } catch (OperationCanceledException) { }
        return task;
    }

    [Fact]
    public async Task A_custom_task_runs_in_its_organization()
    {
        IOperationContext? seen = null;
        var task = await RunAsync("Test.Context", sp =>
        {
            seen = sp.GetRequiredService<IOperationContext>();
            return Task.CompletedTask;
        });

        Assert.Equal(BackgroundTaskStatus.Completed, task.Status);
        Assert.Equal("Thing:1", task.ResultReference);
        Assert.Equal(2, task.MaxRetries);
        Assert.Equal(_pg.RootOrganizationId, seen!.PrimaryOrganizationId);
        Assert.Equal([_pg.RootOrganizationId], seen.VisibleOrganizationIds);
    }

    [Fact]
    public async Task A_handler_whose_save_fails_is_retried()
    {
        var task = await RunAsync("Test.FailedSave", async sp =>
        {
            var query = sp.GetRequiredService<IQueryRepository>().GetOrganizationsQuery(null!);
            var broken = query.CreateNew();
            broken.ParentId = Guid.NewGuid(); // no such organization: the foreign key refuses it
            await query.AddAsync(broken);
        });

        Assert.Equal(BackgroundTaskStatus.Queued, task.Status);
        Assert.Equal(1, task.RetryCount);
        Assert.NotNull(task.ErrorMessage);
    }
}
