using NpgsqlTypes;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.PostgreSQL;

namespace DevInstance.DevCoreApp.Server.Api.Core.Logging;

/// <summary>
/// Configures Serilog with environment-appropriate sinks:
///   - Development: Console sink with structured output
///   - Production:  PostgreSQL sink writing to the ApplicationLogs table, plus Console (full date,
///                  offset and CorrelationId — the only log when the database is down)
///
/// LogScope (IScopeManager/IScopeLog) remains the primary logging API used by
/// application code. It integrates with Serilog via the Microsoft.Extensions.Logging
/// bridge: LogScope → ILogger → Serilog pipeline.
/// </summary>
public static class SerilogConfiguration
{
    public const string ApplicationLogsTable = "\"ApplicationLogs\"";

    public static void ConfigureSerilog(WebApplicationBuilder builder)
    {
        var loggerConfig = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .Enrich.FromLogContext();

        if (builder.Environment.IsDevelopment())
        {
            loggerConfig
                .MinimumLevel.Verbose() // Allow more verbose logging in development
                .WriteTo.Console(
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}");
        }
        else
        {
            var connectionString = builder.Configuration.GetConnectionString("PostgresConnection");

            if (!string.IsNullOrEmpty(connectionString))
            {
                var columnWriters = new Dictionary<string, ColumnWriterBase>
                {
                    { "Id", new IdAutoIncrementColumnWriter() },
                    { "Timestamp", new UtcTimestampColumnWriter() },
                    { "Level", new LevelColumnWriter(true, NpgsqlDbType.Text) },
                    { "Message", new RenderedMessageColumnWriter(NpgsqlDbType.Text) },
                    { "Exception", new ExceptionColumnWriter(NpgsqlDbType.Text) },
                    { "Properties", new PropertiesColumnWriter(NpgsqlDbType.Jsonb) },
                    { "CorrelationId", new SinglePropertyColumnWriter("CorrelationId", PropertyWriteMethod.Raw, NpgsqlDbType.Text) },
                    { "UserId", new SinglePropertyColumnWriter("UserId", PropertyWriteMethod.Raw, NpgsqlDbType.Uuid) },
                    { "OrganizationId", new SinglePropertyColumnWriter("OrganizationId", PropertyWriteMethod.Raw, NpgsqlDbType.Uuid) },
                };

                loggerConfig.WriteTo.PostgreSQL(
                    connectionString: connectionString,
                    tableName: ApplicationLogsTable,
                    columnOptions: columnWriters,
                    needAutoCreateTable: false,
                    respectCase: true,
                    batchSizeLimit: 50,
                    period: TimeSpan.FromSeconds(5));
            }

            // Also write to console in production for container log aggregation
            loggerConfig.WriteTo.Console(
                outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss zzz} {Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}");
        }

        Log.Logger = loggerConfig.CreateLogger();
        builder.Host.UseSerilog();
    }
}
