---
origin: NoCrast
targets: [DevCoreApp]
scope:
  - Server.Api.Core.Logging.SerilogConfiguration
status: applied
related:
  - NoCrast #1260 (docs/Net10MigrationPlan.md, Phase 7a)
---

# Write UTC timestamps to ApplicationLogs, or the PostgreSQL log sink writes nothing

## Why

On a server whose clock is not UTC, the PostgreSQL sink drops every log batch. Serilog reports the failure only to `SelfLog`, so nothing shows in the console and `ApplicationLogs` silently stays empty. Containers usually run in UTC, which hides it; an IIS or VM host in a local time zone shows it at once.

## Current state

| Surface | Pattern | Consequence |
|---|---|---|
| `Server.Api.Core.Logging.SerilogConfiguration` | `{ "Timestamp", new TimestampColumnWriter(NpgsqlDbType.TimestampTz) }` | The writer passes `LogEvent.Timestamp`, a `DateTimeOffset` in the server's local offset. Npgsql 6+ (the one EF Core 10 brings) throws `Cannot write DateTimeOffset with Offset=-08:00:00 to PostgreSQL type 'timestamp with time zone', only offset 0 (UTC) is supported` for the whole batch. |

Found in NoCrast with `SelfLog.Enable(Console.Error)` in a Production run on a UTC-8 machine. A standalone console app with the same sink setup worked, because it resolved the sink's own older Npgsql.

## Proposed change

Replace the timestamp writer with one that writes UTC:

```csharp
{ "Timestamp", new UtcTimestampColumnWriter() },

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
```

## Affected shared surface

- `Server.Api.Core.Logging.SerilogConfiguration`. In NoCrast the change is inside `#region project-specific NoCrast: UTC timestamps`; once DevCoreApp has it, NoCrast can drop the fence.

## Verification

Run the Api outside Development on a machine whose time zone is not UTC (or set `TZ`), make a request, wait for the 5-second batch, and check that `ApplicationLogs` has the request-log row with its `CorrelationId`. Before the change the table stays empty; with `SelfLog` enabled the exception above appears.
