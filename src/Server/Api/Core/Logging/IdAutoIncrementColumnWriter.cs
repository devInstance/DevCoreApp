using NpgsqlTypes;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.PostgreSQL;

namespace DevInstance.DevCoreApp.Server.Api.Core.Logging;

/// <summary>
/// Column writer that generates a new Guid for the Id column.
/// The ApplicationLogs table uses Guid PKs (consistent with DatabaseBaseObject).
/// </summary>
internal class IdAutoIncrementColumnWriter : ColumnWriterBase
{
    public IdAutoIncrementColumnWriter() : base(NpgsqlDbType.Uuid)
    {
    }

    public override object GetValue(LogEvent logEvent, IFormatProvider? formatProvider = null)
    {
        return Guid.NewGuid();
    }
}
