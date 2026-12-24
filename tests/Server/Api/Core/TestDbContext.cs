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
/// A real <see cref="CoreQueryRepository"/> over an in-memory <see cref="ApplicationDbContext"/>, with the
/// production query filters and tracking. The in-memory provider does not enforce indexes; use
/// <c>tests/Server/Integration</c> for what only PostgreSQL can show.
/// </summary>
public sealed class TestDbContext : ApplicationDbContext
{
    public TestDbContext(DbContextOptions options, IOperationContext operationContext)
        : base(options, operationContext)
    {
    }
}
