---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - Server.Api.Core.Logging.SerilogConfiguration
status: applied
related:
  - Tentrie #1315 Linux Support (feature/1315-linux-support)
---

# Production console log: full date, offset and CorrelationId

## Delivery & audit log — DevCoreApp

| Date | Event |
|---|---|
| 2026-12-02 | Delivered from Tentrie `out/`. |
| 2026-12-02 | Applied in DevCoreApp as written, plus the class summary. Checked on the published app in Production: `[2026-12-02 11:32:45 -08:00 INF] <CorrelationId> …`, with the id matching the `X-Correlation-ID` response header. |

## Why

In production, `SerilogConfiguration` already writes to Console as well as to the
`ApplicationLogs` table, and in a container Console is what `docker logs` and journald capture.
The production template was `[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}`:

- It has no date, so logs older than a day can't be ordered.
- It has no offset, so you can't tell whether the time is UTC.
- It has no `CorrelationId`, so a console line can't be matched to its `ApplicationLogs` row or to
  the `correlationId` in an error response.

When the database is down, Console is the only log, so it needs to stand on its own.

## Proposed change

In `SerilogConfiguration.ConfigureSerilog`, production branch:

```csharp
loggerConfig.WriteTo.Console(
    outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss zzz} {Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}");
```

Also update the class summary to say "PostgreSQL sink … plus Console". Development is unchanged.

## Verification

Run with `ASPNETCORE_ENVIRONMENT=Production` and make one request. The console line should
carry a date, an offset and the same correlation id as the `X-Correlation-ID` response header.
