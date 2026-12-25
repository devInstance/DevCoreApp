using System.Text;
using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Notifications;
using DevInstance.DevCoreApp.Server.Database.Postgres;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks.Handlers;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Server.Services.Core.Files;
using DevInstance.DevCoreApp.Server.Services.Core.ImportExport;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications;
using DevInstance.DevCoreApp.Server.Services.Core.Settings;
using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.ImportExport;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Organizations;

/// <summary>What one organization's user can reach of another's, through the real services and SQL.</summary>
public class OrganizationIsolationTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;
    private readonly Mock<INotificationHubService> _hub = new();
    private readonly Mock<IBackgroundWorker> _worker = new();
    private readonly Mock<IFileStorageProvider> _storage = new();
    private byte[] _stored = [];

    public OrganizationIsolationTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
        _storage.Setup(s => s.Name).Returns("Test");
        _storage.Setup(s => s.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Stream content, string _, string _, CancellationToken _) =>
            {
                using var copy = new MemoryStream();
                content.CopyTo(copy);
                _stored = copy.ToArray();
                return new FileUploadResult { Success = true, StoragePath = "a/b", SizeBytes = _stored.Length };
            });
        _storage.Setup(s => s.DownloadAsync("a/b", It.IsAny<CancellationToken>())).ReturnsAsync(() => new MemoryStream(_stored));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IAuthorizationContext As(UserProfile profile)
    {
        var auth = new Mock<IAuthorizationContext>();
        auth.Setup(a => a.CurrentProfile).Returns(profile);
        return auth.Object;
    }

    private async Task<T> ActAsync<T>(Func<IServiceProvider, Task<T>> action, params Guid[] organizations)
    {
        await using var services = _pg.CreateServices(s =>
        {
            s.AddDataProtection();
            s.AddAuthentication();
            s.AddMemoryCache();
            s.ConfigurePostgresIdentityContext();
        });
        await using var scope = services.CreateAsyncScope();
        TwoOrganizations.ActIn(scope.ServiceProvider, organizations);
        return await action(scope.ServiceProvider);
    }

    private FileService Files(IServiceProvider sp, UserProfile profile) => new(
        new IScopeManagerMock(), sp.GetRequiredService<ITimeProvider>(), sp.GetRequiredService<IQueryRepositoryFactory>(), As(profile),
        _storage.Object, new Mock<ISettingsService>().Object, sp.GetRequiredService<IOperationContext>(), sp.GetRequiredService<IMemoryCache>());

    private NotificationService Notifications(IServiceProvider sp, UserProfile profile) => new(
        new IScopeManagerMock(), sp.GetRequiredService<ITimeProvider>(), sp.GetRequiredService<IQueryRepositoryFactory>(), As(profile),
        sp.GetRequiredService<UserManager<ApplicationUser>>(), _worker.Object, _hub.Object, sp.GetRequiredService<IOperationContext>());

    private static MemoryStream Text(string text) => new(Encoding.UTF8.GetBytes(text));

    private Task<string> UploadAsync(UserProfile profile, Guid organization) => ActAsync(async sp =>
        (await Files(sp, profile).UploadAsync(Text("x"), "x.txt", "text/plain", "Thing", "1")).Result!.Id, organization);

    // ---------- Scope ----------

    [Fact]
    public async Task System_scope_covers_one_unit_of_work_and_leaves_the_others_filtered()
    {
        var world = await TwoOrganizations.CreateAsync(_pg);
        var ids = new[] { await UploadAsync(world.UserA, world.A), await UploadAsync(world.UserB, world.B) };

        await ActAsync(async sp =>
        {
            var factory = sp.GetRequiredService<IQueryRepositoryFactory>();
            Task<int> CountAsync(IQueryRepository repo) =>
                repo.GetFileRecordQuery(null!).Select().CountAsync(f => ids.Contains(f.PublicId), Ct);

            await using (var system = factory.CreateSystem())
            {
                Assert.Equal(2, await CountAsync(system));
                await using var during = factory.Create();
                Assert.Equal(1, await CountAsync(during));
                Assert.Equal(1, await CountAsync(sp.GetRequiredService<IQueryRepository>()));
            }

            await using var after = factory.Create();
            Assert.Equal(1, await CountAsync(after));
            Assert.False(sp.GetRequiredService<IOperationContext>().IsSystemScope);
            return true;
        }, world.A);
    }

    // ---------- Files ----------

    [Fact]
    public async Task A_file_of_another_organization_is_not_found_by_list_or_id()
    {
        var world = await TwoOrganizations.CreateAsync(_pg);
        var mine = await UploadAsync(world.UserA, world.A);
        var theirs = await UploadAsync(world.UserB, world.B);

        await ActAsync(async sp =>
        {
            var files = Files(sp, world.UserA);
            Assert.Equal([mine], (await files.GetByEntityAsync("Thing", "1")).Result!.Items.Select(f => f.Id).Where(id => id == mine || id == theirs));
            await Assert.ThrowsAsync<RecordNotFoundException>(() => files.DownloadAsync(theirs));
            await Assert.ThrowsAsync<RecordNotFoundException>(() => files.GetUrlAsync(theirs));
            await Assert.ThrowsAsync<RecordNotFoundException>(() => files.GetThumbnailAsync(theirs));
            await Assert.ThrowsAsync<RecordNotFoundException>(() => files.DeleteAsync(theirs));
            return true;
        }, world.A);
    }

    [Fact]
    public async Task A_user_without_an_organization_sees_no_files_and_cannot_upload()
    {
        var world = await TwoOrganizations.CreateAsync(_pg);
        var file = await UploadAsync(world.UserA, world.A);
        _storage.Invocations.Clear();

        await ActAsync(async sp =>
        {
            var files = Files(sp, world.UserB);
            Assert.Empty((await files.GetByEntityAsync("Thing", "1")).Result!.Items);
            await Assert.ThrowsAsync<RecordNotFoundException>(() => files.DownloadAsync(file));
            await Assert.ThrowsAsync<BusinessRuleException>(() => files.UploadAsync(Text("x"), "x.txt", "text/plain"));
            return true;
        });

        _storage.Verify(s => s.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------- Notifications ----------

    [Fact]
    public async Task A_notification_of_another_organization_is_not_found_by_list_or_id()
    {
        var world = await TwoOrganizations.CreateAsync(_pg);
        var theirs = await ActAsync(async sp =>
            (await Notifications(sp, world.UserB).SendAsync(world.UserB.Id, NotificationType.Info, "t", "m")).Result!.Id, world.B);

        foreach (var visible in new Guid[][] { [world.A], [] })
        {
            await ActAsync(async sp =>
            {
                // Asked for by the owner's own profile, so only the organization can hide them.
                var notifications = Notifications(sp, world.UserB);
                Assert.Empty((await notifications.GetNotificationsAsync(world.UserB.Id)).Result!.Items);
                Assert.Equal(0, (await notifications.GetUnreadCountAsync(world.UserB.Id)).Result);
                await Assert.ThrowsAsync<RecordNotFoundException>(() => notifications.MarkAsReadAsync(theirs));
                return true;
            }, visible);
        }

        Assert.Equal(1, await ActAsync(async sp => (await Notifications(sp, world.UserB).GetUnreadCountAsync(world.UserB.Id)).Result, world.B));
    }

    [Fact]
    public async Task Sending_to_another_organization_uses_the_recipients_preferences_and_unread_count()
    {
        var world = await TwoOrganizations.CreateAsync(_pg);
        await using (var db = _pg.CreateContext())
        {
            db.UserNotificationPreferences.Add(new UserNotificationPreference
            {
                Id = Guid.NewGuid(), UserProfileId = world.UserB.Id, OrganizationId = world.B, NotificationCategory = "Quiet",
                InAppEnabled = false, EmailEnabled = false
            });
            await db.SaveChangesAsync(Ct);
        }

        await ActAsync(async sp =>
        {
            var sender = Notifications(sp, world.UserA);
            Assert.Null((await sender.SendAsync(world.UserB.Id, NotificationType.Info, "t", "m", category: "Quiet")).Result);
            _worker.Verify(w => w.SubmitAsync(It.IsAny<BackgroundRequestItem>()), Times.Never);

            await sender.SendAsync(world.UserB.Id, NotificationType.Info, "1", "m");
            await sender.SendAsync(world.UserB.Id, NotificationType.Info, "2", "m");
            return true;
        }, world.A);

        _hub.Verify(h => h.SendUnreadCountAsync(world.UserB.ApplicationUserId, 1), Times.Once);
        _hub.Verify(h => h.SendUnreadCountAsync(world.UserB.ApplicationUserId, 2), Times.Once);
    }

    // ---------- Import ----------

    private const int LargeImport = 501; // above the size that is committed inline

    private ImportExportService Import(IServiceProvider sp, UserProfile profile, IImportHandler handler) => new(
        new IScopeManagerMock(), sp.GetRequiredService<ITimeProvider>(), sp.GetRequiredService<IQueryRepositoryFactory>(), As(profile),
        Files(sp, profile), sp.GetRequiredService<IOperationContext>(), [handler], [], _worker.Object, sp);

    private static MemoryStream Csv() =>
        Text("Name\n" + string.Join("\n", Enumerable.Range(1, LargeImport).Select(i => $"{Guid.NewGuid():N}-{i}")));

    private static readonly List<ImportColumnMappingItem> NameColumn = [new() { SourceColumnIndex = 0, TargetField = "Name" }];

    private static Mock<IImportHandler> ThingHandler()
    {
        var handler = new Mock<IImportHandler>();
        handler.Setup(h => h.EntityType).Returns("Thing");
        handler.Setup(h => h.ValidateRowAsync(It.IsAny<Dictionary<string, string?>>(), It.IsAny<IServiceProvider>())).ReturnsAsync(() => new ImportRowValidation());
        return handler;
    }

    [Fact]
    public async Task An_import_into_a_second_organization_runs_there_in_the_background()
    {
        var world = await TwoOrganizations.CreateAsync(_pg);
        BackgroundRequestItem? queued = null;
        _worker.Setup(w => w.Submit(It.IsAny<BackgroundRequestItem>())).Callback<BackgroundRequestItem>(i => queued = i);
        var handler = ThingHandler();
        Guid? committedIn = null;
        handler.Setup(h => h.CommitAsync(It.IsAny<List<Dictionary<string, string?>>>(), It.IsAny<IServiceProvider>()))
            .ReturnsAsync((List<Dictionary<string, string?>> rows, IServiceProvider sp) =>
            {
                committedIn = sp.GetRequiredService<IOperationContext>().PrimaryOrganizationId;
                return new ImportCommitResult { ImportedRows = rows.Count };
            });

        // Primary in A, importing into B.
        var sessionId = await ActAsync(async sp =>
        {
            var import = Import(sp, world.UserA, handler.Object);
            var session = (await import.ValidateAsync(Csv(), "things.csv", "Thing", NameColumn, TwoOrganizations.PublicId(world.B))).Result!.SessionId;
            await import.CommitAsync(session);
            return session;
        }, world.A, world.B);

        Assert.Equal(world.B, queued!.OrganizationId);

        // What the worker does with it: a scope that sees only the task's organization.
        await using var services = _pg.CreateServices(s =>
        {
            s.AddMemoryCache();
            s.AddScoped<IImportExportService>(sp => Import(sp, world.UserA, handler.Object));
        });
        await using var scope = services.CreateAsyncScope();
        TwoOrganizations.ActIn(scope.ServiceProvider, queued.OrganizationId!.Value);
        await new ImportDataTaskHandler(new IScopeManagerMock()).HandleAsync(
            System.Text.Json.JsonSerializer.Serialize((ImportDataRequest)queued.Content), scope.ServiceProvider, Ct);

        Assert.Equal(world.B, committedIn);
        await using var db = _pg.CreateSystemContext();
        var stored = await db.ImportSessions.SingleAsync(s => s.PublicId == sessionId, Ct);
        Assert.Equal((ImportSessionStatus.Completed, LargeImport), (stored.Status, stored.ImportedRows));
    }

    [Fact]
    public async Task An_import_task_whose_session_is_not_in_its_organization_fails()
    {
        await using var services = _pg.CreateServices();
        await using var scope = services.CreateAsyncScope();
        TwoOrganizations.ActIn(scope.ServiceProvider, _pg.RootOrganizationId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new ImportDataTaskHandler(new IScopeManagerMock())
            .HandleAsync("{\"SessionId\":\"nope\"}", scope.ServiceProvider, Ct));
    }

    [Fact]
    public async Task An_import_needs_an_organization_the_user_can_see()
    {
        var world = await TwoOrganizations.CreateAsync(_pg);
        var orgB = TwoOrganizations.PublicId(world.B);

        await ActAsync(async sp => await Assert.ThrowsAsync<RecordNotFoundException>(() =>
            Import(sp, world.UserA, ThingHandler().Object).ValidateAsync(Csv(), "things.csv", "Thing", NameColumn, orgB)), world.A);
        await ActAsync(async sp => await Assert.ThrowsAsync<BusinessRuleException>(() =>
            Import(sp, world.UserA, ThingHandler().Object).ValidateAsync(Csv(), "things.csv", "Thing", NameColumn, orgB)));
    }
}
