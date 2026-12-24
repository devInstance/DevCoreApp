# Core sync report: DevCoreApp, Tentrie, ThreadIQ, NoCrast

_Snapshot of 2026-12-24. The work that follows from it is in [CoreSyncTasks.md](CoreSyncTasks.md)._

| Repo | Commit compared |
|---|---|
| DevCoreApp | `3e41b7c` (`master`) |
| Tentrie | `78a5999` (`master`) |
| ThreadIQ | `fa3c274` (`main`) |
| NoCrast | `1b64d41` (`master`) |

## Summary

- **Tentrie is almost in step.** 95 % of the shared files it has in common with DevCoreApp are identical. It is
  ahead on Linux hosting and S3 storage, and behind only on the Amazon SES provider.
- **ThreadIQ has drifted most, in both directions.** It holds the most reusable features DevCoreApp lacks (MCP server,
  personal access tokens, OAuth, mailbox and calendar integrations). It also still runs older versions of core
  services that DevCoreApp has since fixed, including one security fix.
- **NoCrast has a deliberate subset of Core.** It took the host, auth, background tasks and email. Organizations are
  dormant, and permissions, settings, files and the admin UI are absent by its own decision. It found four Core bugs.
- **DevCoreApp has bugs its forks already fixed.** The most serious: background tasks cannot be saved, so
  queued email is never sent.
- **The sync process is the bottleneck.** 12 documents wait in DevCoreApp's `in/`, 6 more were written in forks and never
  delivered, and several ThreadIQ features have no document at all.

## How far apart the code is

Product prefixes, `using` order, whitespace and line endings were ignored. Files under `App/`, migrations and vendored
libraries were left out. A file counts as shared when its path has no `App/` segment (Rule 4 in the root `CLAUDE.md`).

| Fork | In both | Identical | Different | Only in the fork | Only in DevCoreApp |
|---|---:|---:|---:|---:|---:|
| Tentrie | 619 | 586 | 33 | 30 | 6 |
| ThreadIQ | 585 | 382 | 203 | 214 | 40 |
| NoCrast | 151 | 88 | 63 | 41 | 474 |

"Only in the fork" includes tests and some product files that sit outside `App/`, so it is not a count of missing features.

## Feature matrix

**Yes** = present. **Older** = present, but behind DevCoreApp. **More** = present, with additions DevCoreApp lacks.

| Core feature | DevCoreApp | Tentrie | ThreadIQ | NoCrast |
|---|---|---|---|---|
| JWT sign-in with refresh tokens | Yes | Yes | More | More |
| Users, roles, permissions | Yes | Yes | Older | No |
| Organizations and data scoping | Yes | Yes | More | Dormant |
| API keys | Yes | Yes | Older | No |
| Personal access tokens | No | No | **Yes** | No |
| MCP server, OAuth for MCP clients | No | No | **Yes** | No |
| Settings | Yes | Yes | Older | No |
| Feature flags | Yes | Yes | More on the client, older admin | No |
| Audit log | Yes | Yes | Yes | No |
| Background tasks | Yes, with a bug | Yes, same bug | More | Yes, fixed |
| Webhooks | Yes | Yes | Older | No |
| Import / export | Yes | Yes | More | No |
| Notifications (SignalR) | Yes | Yes | Yes | No |
| Multi-word search | No | No | **Yes** | No |
| File storage, local disk | Yes, unsafe default | **Fixed** | Older | No |
| File storage, S3 | Stub | **Yes** | Stub | No |
| Thumbnails, files listed by entity | No | No | **Yes** | No |
| Email: MailKit | Yes | Yes | Yes | Yes |
| Email: Amazon SES | **Yes** | No | No | No |
| Email: plain SMTP | Yes | Yes | Stub | No |
| Mailbox and calendar (Microsoft Graph) | No | No | **Yes** | No |
| Health checks, Serilog, correlation id | Yes | Yes | Yes | Yes |
| Reverse proxy support | Yes | Yes | No | No |
| Data-protection keys that survive a deploy | No | **In the database** | On disk | No |
| Linux container deployment | No | **Yes** | No | No |
| SQL Server provider (not actively developed) | Code only, migrations incomplete | Code only, migrations incomplete | Older | No |
| Desktop / Mobile clients | Both | Both | Both | Desktop only |
| Database-backed integration tests | No | Yes | No | Yes |

## Core features missing in DevCoreApp

### Bugs already fixed in a fork

| Problem in DevCoreApp | Fixed in | Evidence |
|---|---|---|
| **Background tasks cannot be saved.** `BackgroundTask.CreatedById` is a required foreign key that `BackgroundWorker.SubmitAsync` never sets. Without an organization, `OrganizationId` is invalid too. `Submit` only logs the failure, so password-reset and confirmation email silently never goes out. | NoCrast; ThreadIQ made `CreatedById` nullable | Code and schema agree. The local development database has 3 `EmailLogs` rows and 0 `BackgroundTasks` rows, which fits. Tentrie has the same code. |
| **Uploads can be read without signing in.** `StorageConfiguration:BasePath` is `wwwroot/file-storage`, and `UseStaticFiles()` serves that folder. The client's file name is also used unchecked in the path. | Tentrie | Same code here; Tentrie confirmed an anonymous `200`. |
| **Users are signed out at random.** Two open tabs trip refresh-token reuse detection, and any server error during a refresh ends the session. | NoCrast, ThreadIQ | None of the fix is in `Client.Services/Core/Auth`. |
| **`ApplicationLogs` stays empty on servers that are not on UTC.** Npgsql rejects the local-offset timestamp. | NoCrast | `SerilogConfiguration` still uses `TimestampColumnWriter`. |
| **Packages with known vulnerabilities.** | ThreadIQ is on newer versions | `dotnet list package --vulnerable` reports 6 packages for the Api project, 3 of them with high-severity advisories. |

### Features

| Feature | From | Document |
|---|---|---|
| Docker, Caddy, Postgres with WAL-G backups, runbook | Tentrie | In `in/` |
| Terraform for AWS, `deploy.sh`, release pipeline over SSM | Tentrie | **None.** Added after the container document |
| Data-protection keys in the database | Tentrie | In `in/` |
| Working S3 provider, provider switch, contract tests | Tentrie | In `in/` |
| Mailbox and calendar ports with Microsoft Graph adapters, including send and HTML | ThreadIQ | In `in/` (3 documents) |
| Mail sync that resumes after an interrupted run | ThreadIQ | Written, not delivered |
| OAuth sign-in for MCP clients | ThreadIQ | Written, not delivered |
| Personal access tokens and the MCP host (OAuth depends on both) | ThreadIQ | **None** |
| Multi-word search (`SearchTokens`) | ThreadIQ | In `in/` |
| Feature flags in `api/me`, `Feature:<name>` client policies, `[RequireFeature]` | ThreadIQ | **None** |
| Image thumbnails, inline content, files listed by entity | ThreadIQ | **None** |
| Import column aliases, field groups, sample values | ThreadIQ | **None** |
| Organization contact fields, separate list and detail pages | ThreadIQ | **None** (fenced) |
| "Stay logged in" | NoCrast, ThreadIQ | Written by NoCrast, not delivered |
| Microsoft Entra sign-in | ThreadIQ | In `in/`, but a plan only; no repo has the code |
| Soft delete | Tentrie | In `in/`, but a proposal only; no repo has the code |

### Extension points every fork needs

All three forks fence the same few shared files to plug in product code. DevCoreApp could offer a hook in each and
remove most of these fences:

- `Program.cs`: product services, seeders and task handlers
- `ApplicationDbContext`: product entities and their configuration
- `IQueryRepository` / `CoreQueryRepository`: product queries
- `PermissionDefinitions` and `PermissionSeeder`: product permissions and default grants
- `BackgroundWorker`: product task types and retry counts
- `NavMenu`, `MainLayout` and the `/` route: product navigation and home page
- `ThemeService` / `ThemeToggle`: product themes

ThreadIQ carries 103 fence markers, NoCrast 50 and Tentrie about 20.

## Core features missing in the forks

### Tentrie

- **Amazon SES email provider**, including `EmailConfiguration:Provider`. Tentrie's production setup already has the SES
  identity and IAM permission, and email is switched off until this arrives.
- The canonical `ReverseProxyHosting` and `SerilogConfiguration`. Behavior is the same; only wording differs.
- Every DevCoreApp bug listed above except file storage.

### ThreadIQ

Most of this is described in two documents already waiting in ThreadIQ's `in/`.

- **Security: API keys of deactivated users keep working.** `ApiKeyAuthenticationHandler` does not check the owner's
  account status. Apply this first.
- Settings: changes in the admin UI do not clear the cache, and saving a sensitive setting with an empty value erases it.
- Email: no guard against sending a queued message twice.
- Core services that still use `ApplicationDbContext` directly: accounts, JWT, roles, permissions, API-key snapshots
  and the stuck-email health check. The query classes for them are missing.
- API keys and webhooks have no organization scope.
- Reverse proxy support, SkiaSharp for Linux and the production log format. All three are needed before a move to Linux.
- Safe storage paths. Its deploy script moves uploads outside the web root, so only the default setting is exposed.
- Amazon SES provider, working SMTP provider.
- Provider choice at startup (`Database:Provider`) and the SQL Server unit of work. Low priority: SQL Server is not actively developed.

### NoCrast

Absent by decision (decisions D4 and D5 in its own `docs/Net10MigrationPlan.md`), so these are options rather than debts: permissions and
roles, active organizations, API keys, settings, feature flags, audit log, webhooks, import/export, SignalR
notifications, file storage, the admin UI, the Mobile client, SQL Server and server-side mocks.

Real gaps:

- Reverse proxy support and persistent data-protection keys, both needed for Linux.
- `await using` scopes in `BackgroundTaskWorker`.
- Toolkit versions: BlazorToolkit 10.5.2 against 10.7.0, and the separate Components package.
- Amazon SES provider.
- It is not named as a fork in DevCoreApp's `CLAUDE.md` or `docs/migration/README.md`, so nothing is sent to it.

## Package versions

| Package | DevCoreApp | Tentrie | ThreadIQ | NoCrast | Target |
|---|---|---|---|---|---|
| ASP.NET Core, EF Core, Extensions | 10.0.14 | 10.0.14 | 10.0.16 | 10.0.13 | 10.0.16 |
| Npgsql.EntityFrameworkCore | 10.0.0 | 10.0.0 | 10.0.4 | 10.0.0 | 10.0.4 |
| MailKit | 4.15.0 | 4.15.0 | 5.1.0 | 4.18.1 | 5.1.0 |
| System.Text.Json | 10.0.3 | 10.0.3 | 10.0.16 | – | 10.0.16, or remove |
| BlazorToolkit | 10.7.0 | 10.7.0 | 10.7.0 | 10.5.2 | 10.8.0 when published |
| WebServiceToolkit | 10.3.2 | 10.3.2 | 10.3.2 | 10.3.2 | 10.3.4 when published |
| SkiaSharp | 3.* | 3.* | 4.159.0 | – | Decide |
| xunit.v3 | 3.2.2 | 3.2.2 | 4.0.4 | 3.2.2 | Decide |

A test project with the target versions of the first four rows had no known vulnerabilities on 2026-12-24. On the same day
nuget.org had BlazorToolkit 10.7.1, WebServiceToolkit 10.3.3 and WebServiceToolkit.Common 10.4.0 as the latest, so the 10.8 upgrade cannot start.

## State of the sync documents

| Where | Documents | State |
|---|---|---|
| DevCoreApp `in/` | 12 | Waiting. In the soft-delete document, the unit-of-work part is already done here |
| ThreadIQ `out/` | `2026-12-09-mail-sync-resumable-delta`, `2026-12-16-mcp-oauth` | Never delivered |
| NoCrast `out/` | `2026-10-18-vulnerable-package-pins`, `2026-11-05-background-task-required-keys`, `2026-11-05-serilog-postgres-utc-timestamp`, `2026-12-01-jwt-multi-tab-refresh-and-remember-me` | Never delivered |
| ThreadIQ `in/` | 2 catch-up documents of 2026-11-07, plus the toolkit upgrade | Waiting |
| DevCoreApp `out/` | `2026-11-23-ses-email-provider` | Not delivered to Tentrie or ThreadIQ |
| DevCoreApp `out/` | The older documents | Still marked `pending`, although ThreadIQ archived them as applied and Tentrie's code contains them |

## Limits of this comparison

- It compares code. No fork was built, run or tested for it.
- In DevCoreApp, a Release publish of the Api project was run and succeeded with both clients included.
- The background-task bug was confirmed from code and schema, not by triggering a failing insert.
