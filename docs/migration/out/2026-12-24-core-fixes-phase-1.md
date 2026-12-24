---
origin: DevCoreApp
targets: [Tentrie, ThreadIQ, NoCrast]
scope:
  - Server.Database.Core.Models.BackgroundTasks.BackgroundTask
  - Server.Database.Core.Data.OrganizationStampInterceptor
  - Server.Services.Core.Background.BackgroundWorker, BackgroundRequestItem
  - Server.Services.Core.Authentication.JwtAuthService
  - Shared.Model.Core.Authentication (JwtSettings, JwtLoginRequest)
  - Client.Services.Core.Auth (AuthTokenStore, TokenRefresher, AuthTokenHandler, AuthTokens, TokenStorage, AuthService)
  - Client.Desktop.Core.UI.Pages.Account.Login, Client.Mobile.Core.UI.Pages.Login
  - Server.StorageProcessor.* and Server.Api Program (AddFileStorage)
  - Server.Api.Core.Logging (UtcTimestampColumnWriter, SerilogConfiguration)
  - tests/Server/Integration (new project)
status: pending
related:
  - "#1396: Re-sync wth product project dec 2026"
  - docs/CoreSyncTasks.md — D1 to D5; fork tasks E2, T3, N1, N2
---

# Background tasks, sessions, storage, log and package fixes

## Why

Five faults in shared code, each already fixed in at least one fork. This is the common version.

## What each fork needs

| Change | Tentrie | ThreadIQ | NoCrast |
|---|---|---|---|
| 1. Background tasks | Yes | Interceptor and root organization only (`CreatedById` is already nullable) | Has it; remove the fence |
| 2. Sessions | Yes | Take the shared version | Has it; remove the fences, keep the user-name sign-in one |
| 3. Storage | Has it | Yes; its S3 is a stub | No file storage |
| 4. Log time | Yes | Yes | Has it; remove the fence |
| 5. Packages | Yes | MailKit and IdentityModel are done | Yes |
| 6. Integration tests | Has its own project | Optional | Has its own |

## Proposed change

1. **Background tasks.** Make `BackgroundTask.CreatedById` a `Guid?` and `CreatedBy` nullable, with one generated migration
   (`BackgroundTaskOptionalCreator`). `BackgroundWorker.ResolveOrganizationAsync` uses the submitter's organization,
   otherwise the root one, and throws when there is none. Delete `UnscopedInsertsAllowed` from
   `OrganizationStampInterceptor`: no type is exempt.
2. **Sessions.** Copy the six client files and `JwtAuthService`. Tabs re-read the stored session before refreshing, a server
   error no longer ends it, and reuse within `RefreshTokenReuseGraceSeconds` (60) of a rotation is refused without revoking
   every session. "Stay logged in" on both login pages picks `RefreshTokenExpirationDays` or
   `SessionRefreshTokenExpirationHours` (24). The Mobile page has it on by default. No migration.
3. **Storage.** As in Tentrie's `2026-11-18-storage-path-and-s3-provider`, without changes. **Move existing files** from
   `wwwroot/file-storage` to the new `BasePath`; `FileRecords.StoragePath` values stay valid.
4. **Log time.** `UtcTimestampColumnWriter` replaces `TimestampColumnWriter`.
5. **Packages.** Microsoft.* 10.0.16, Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4, MailKit 5.1.0 (`SendAsync` takes a
   `SendRequest` and returns a response with `ResponseText`), BlazorToolkit 10.7.1. Pin the IdentityModel family to 8.25.0 and
   `Microsoft.Bcl.Cryptography` to 10.0.16.
6. **Integration tests.** `tests/Server/Integration` creates one PostgreSQL database per test class and skips when there is no
   server. Rename `DEVCOREAPP_TEST_PG` per fork.

## Verification

- `dotnet list package --vulnerable --include-transitive` is clean.
- Request a password reset while signed out: `BackgroundTasks` gets a row under the root organization with no creator.
- Send the same refresh token twice in a row: the second call fails, and the session from the first still refreshes.
- `GET /file-storage/<path>` returns 404.
- In Production mode on a machine that is not on UTC, `ApplicationLogs` gets rows.
