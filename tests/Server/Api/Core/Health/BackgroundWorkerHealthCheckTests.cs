#nullable enable

using DevInstance.DevCoreApp.Server.Api.Core.Health;
using DevInstance.DevCoreApp.Server.Database.Core.Models.BackgroundTasks;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Moq;
using System;
using System.Threading.Tasks;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Health;

public sealed class BackgroundWorkerHealthCheckTests
{
    [Fact]
    public async Task An_anonymous_probe_reports_a_stuck_task_of_any_organization()
    {
        var factory = new TestRepositoryFactory(TestRepositoryFactory.NewDatabase(), new TestOperationContext());
        await using (var db = factory.CreateContext())
        {
            db.BackgroundTasks.Add(new BackgroundTask
            {
                Id = Guid.NewGuid(), PublicId = "stuck", TaskType = "T", Payload = "x", Status = BackgroundTaskStatus.Running,
                StartedAt = DateTime.UtcNow.AddHours(-1), OrganizationId = Guid.NewGuid()
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        var worker = new Mock<IBackgroundWorker>();
        worker.Setup(w => w.LastHeartbeat).Returns(DateTime.UtcNow);

        var result = await new BackgroundWorkerHealthCheck(worker.Object, factory)
            .CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Equal(1, result.Data["dbRunningCount"]);
    }
}
