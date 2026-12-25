#nullable enable

using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Postgres.Data;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Server.Tests.Core;

/// <summary>
/// Hands out repositories over one shared in-memory database.
/// <para>
/// Each <see cref="Create"/> builds a fresh context, exactly as the production factory does, so a
/// service opening its own unit of work behaves the same here. <c>ownsContext: false</c> because the
/// test owns the lifetimes — a service's <c>await using</c> would otherwise dispose a context the
/// test still wants to read through.
/// </para>
/// </summary>
public sealed class TestRepositoryFactory : IQueryRepositoryFactory
{
    private readonly DbContextOptions options;
    private readonly IOperationContext operationContext;
    private readonly IScopeManager logManager = new IScopeManagerMock();
    private readonly ITimeProvider timeProvider;

    /// <param name="timeProvider">Stamps CreateDate/UpdateDate; pinned by default. Pass a moving
    /// clock when a test orders rows by creation time.</param>
    public TestRepositoryFactory(DbContextOptions options, IOperationContext operationContext, ITimeProvider? timeProvider = null)
    {
        this.options = options;
        this.operationContext = operationContext;
        this.timeProvider = timeProvider ?? TimerProviderMock.CreateTimerProvider();
    }

    public TestDbContext CreateContext() => new(options, operationContext);

    public IQueryRepository Create()
        => new CoreQueryRepository(logManager, timeProvider, CreateContext());

    /// <summary>Reads every organization's rows, as the production factory's system scope does.</summary>
    public TestDbContext CreateSystemContext() => new(options, new SystemScopeOperationContext(operationContext));

    public IQueryRepository CreateSystem()
        => new CoreQueryRepository(logManager, timeProvider, CreateSystemContext());

    /// <summary>A database nobody else shares, so tests never see each other's rows.</summary>
    public static DbContextOptions NewDatabase()
        => new DbContextOptionsBuilder()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
}
