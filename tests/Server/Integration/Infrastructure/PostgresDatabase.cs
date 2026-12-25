using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Postgres;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Seeding;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Infrastructure;

/// <summary>
/// A throwaway PostgreSQL database per test class: created, migrated with the real Postgres
/// migrations and seeded with the organization seeder, then dropped.
/// Server: env DEVCOREAPP_TEST_PG, a login allowed to CREATE DATABASE (default:
/// <c>PostgresConnection</c> of the Api's appsettings.json). When the server can't be reached every test is skipped with the reason.
/// </summary>
public sealed class PostgresDatabase : IAsyncLifetime
{
    public const string ConnectionEnvVar = "DEVCOREAPP_TEST_PG";

    private string? _skipReason;
    private string? _failReason;

    public string ConnectionString { get; private set; } = string.Empty;
    public string DatabaseName { get; } = "devcoreapp_test_" + Guid.NewGuid().ToString("N")[..12];
    public Guid RootOrganizationId { get; private set; }

    /// <summary>Operation context used for every context this fixture creates (org stamping and filter).</summary>
    public TestOperationContext OperationContext { get; } = new();

    private static string ServerConnectionString =>
        Environment.GetEnvironmentVariable(ConnectionEnvVar) is { Length: > 0 } cs ? cs
            : new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "api-appsettings.json"))
                .Build().GetConnectionString("PostgresConnection")!;

    public async ValueTask InitializeAsync()
    {
        var server = new NpgsqlConnectionStringBuilder(ServerConnectionString) { Database = "postgres", Pooling = false };
        try
        {
            await using var admin = new NpgsqlConnection(server.ConnectionString);
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{DatabaseName}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            _skipReason = $"PostgreSQL not reachable ({ConnectionEnvVar} or the Api's appsettings.json): {ex.Message}";
            return;
        }

        ConnectionString = new NpgsqlConnectionStringBuilder(ServerConnectionString) { Database = DatabaseName }.ConnectionString;

        await using (var db = CreateContext())
        {
            // Checked first: MigrateAsync refuses to run while the model has changes with no migration.
            if (db.Database.HasPendingModelChanges())
            {
                _failReason = "The EF model has changes with no migration. Generate one: dotnet ef migrations add <Name> "
                    + "--project src/Server/Database/Postgres --startup-project src/Server/Api";
                return;
            }
            await db.Database.MigrateAsync();
            await new OrganizationDataSeeder(db).SeedAsync();

            RootOrganizationId = await db.Tenants.Where(t => t.Subdomain == "default")
                .Select(t => t.RootOrganizationId!.Value).SingleAsync();
        }

        OperationContext.PrimaryOrganizationId = RootOrganizationId;
        OperationContext.VisibleOrganizationIds = new HashSet<Guid> { RootOrganizationId };
    }

    public async ValueTask DisposeAsync()
    {
        if (_skipReason != null)
            return;

        NpgsqlConnection.ClearAllPools();
        var server = new NpgsqlConnectionStringBuilder(ServerConnectionString) { Database = "postgres", Pooling = false };
        await using var admin = new NpgsqlConnection(server.ConnectionString);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Call first in every test: skips when there is no database server, fails when the model has
    /// no migration yet.
    /// </summary>
    public void EnsureReady()
    {
        if (_skipReason != null)
            Assert.Skip(_skipReason);
        if (_failReason != null)
            Assert.Fail(_failReason);
    }

    /// <summary>A fresh context on the test database, with the real interceptors.</summary>
    public ApplicationDbContext CreateContext() => CreateContext(OperationContext);

    /// <summary>Like <see cref="CreateContext()"/>, but reads every organization's rows.</summary>
    public ApplicationDbContext CreateSystemContext() => CreateContext(new SystemScopeOperationContext(OperationContext));

    private PostgresApplicationDbContext CreateContext(IOperationContext operationContext)
    {
        var options = new DbContextOptionsBuilder<PostgresApplicationDbContext>()
            .UseNpgsql(ConnectionString, b => b.MigrationsAssembly("DevInstance.DevCoreApp.Server.Database.Postgres"))
            .Options;
        return new PostgresApplicationDbContext(options, operationContext);
    }

    /// <summary>
    /// A container wired the way the app wires its database: scoped repository, unit-of-work factory and
    /// the background operation context.
    /// </summary>
    public ServiceProvider CreateServices(Action<IServiceCollection>? configure = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:PostgresConnection"] = ConnectionString })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IScopeManager>(new IScopeManagerMock());
        services.AddSingleton<ITimeProvider>(new TestClock());
        services.AddScoped<BackgroundOperationContext>();
        services.AddScoped<IOperationContext>(sp => sp.GetRequiredService<BackgroundOperationContext>());
        services.ConfigurePostgresDatabase(configuration);
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }
}
