using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;

namespace DevInstance.DevCoreApp.Integration.Tests.Infrastructure;

public sealed class TestContextFactory(PostgresDatabase pg) : IAppDbContextFactory
{
    public ApplicationDbContext CreateDbContext() => pg.CreateContext();
    public ApplicationDbContext CreateSystemDbContext() => pg.CreateSystemContext();
}
