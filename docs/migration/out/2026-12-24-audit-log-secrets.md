---
origin: DevCoreApp
targets: [Tentrie, ThreadIQ]
scope:
  - Server.Database.Postgres.Migrations.AuditTriggerExtensions
  - Server.Database.Core.Data.AuditInterceptor
  - Server.Services.Core.Authentication.ConfigurationExtensions
  - tests/Server/Integration/Core/Data
status: pending
related:
  - "#1396: Re-sync wth product project dec 2026"
  - docs/CoreSyncTasks.md (D24)
---

# Keep password hashes out of the audit log, and clean old rows

NoCrast has no audit log, so it does not need this.

## Why

The PostgreSQL trigger on `AspNetUsers` copies whole rows into `AuditLogs`, password hash and security stamp included. It does not
know `[AuditExclude]`. Older rows also hold refresh-token and API-key hashes and plain-text webhook secrets. The value of a setting
marked `IsSensitive` was copied as well.

## Proposed change

1. First apply the `[AuditExclude]` attributes from [2026-12-24-core-features-phase-3](2026-12-24-core-features-phase-3.md), or new rows
   keep getting the values that step 5 removes.
2. Copy `AuditTriggerExtensions.cs`: the function has an `excluded` list, and `RemoveFromAuditLog` is new.
3. In `AuditInterceptor`, leave out `Setting.Value` when the setting is or was sensitive.
4. In `MigrateAndSeedAsync`, raise the command timeout around `MigrateAsync`. The cleanup rewrote 200,000 user rows in 14 seconds on
   a development machine; the default limit is 30.
5. Run `dotnet ef migrations add ExcludeSecretsFromAuditLog`. It must come out empty. Copy the bodies of `Up` and `Down` from
   DevCoreApp's migration. The owner approved this raw SQL on 2026-12-24.
6. Copy the two tests `AuditLogSecretsTests` and `AuditLogCleanupTests`. In the second, set `Before` to the fork's previous migration.
   ThreadIQ has no `tests/Server/Integration` yet; take that project first.

## What it does not do

- It changes only `AuditLogs`. Live hashes and secrets stay as they are, so nobody is signed out and webhooks keep working.
- Old database backups still hold the values. Replace webhook secrets after the release.
- Old rows of sensitive settings are not cleaned.

## Verification

```sql
SELECT count(*) FROM "AuditLogs"
WHERE "TableName" IN ('AspNetUsers', 'RefreshTokens', 'ApiKeys', 'WebhookSubscriptions')
  AND concat("OldValues", "NewValues") ~ '"(PasswordHash|SecurityStamp|TokenHash|ReplacedByTokenHash|KeyHash|Secret)"';
```

It returns 0 after the release, and still 0 after a user signs in and changes their password.
