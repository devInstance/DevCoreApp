using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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

        await using var check = _pg.CreateContext();
        Assert.Equal(childId, (await check.BackgroundTasks.SingleAsync(t => t.Id == taskId, TestContext.Current.CancellationToken)).OrganizationId);
    }
}
