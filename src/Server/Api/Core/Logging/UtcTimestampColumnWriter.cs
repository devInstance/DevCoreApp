using NpgsqlTypes;
using Serilog.Events;
using Serilog.Sinks.PostgreSQL;

namespace DevInstance.DevCoreApp.Server.Api.Core.Logging;

/// <summary>
/// Writes the event time in UTC. The sink's own <c>TimestampColumnWriter</c> passes the server's local
/// offset, which Npgsql refuses for <c>timestamptz</c>: on a server that is not on UTC every batch was
/// dropped, and only Serilog's <c>SelfLog</c> said so.
/// </summary>
internal class UtcTimestampColumnWriter : ColumnWriterBase
{
    public UtcTimestampColumnWriter() : base(NpgsqlDbType.TimestampTz)
    {
    }

    public override object GetValue(LogEvent logEvent, IFormatProvider? formatProvider = null)
    {
        return logEvent.Timestamp.UtcDateTime;
    }
}
