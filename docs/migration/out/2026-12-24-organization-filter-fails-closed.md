---
origin: DevCoreApp
targets: [ThreadIQ, Tentrie, NoCrast]
scope:
  - Server.Database.Core.ApplicationDbContext
  - Server.Database.Core.Data.IOperationContext
  - Server.Database.Core.Data.SystemScopeOperationContext
  - Server.Database.Core.Data.IAppDbContextFactory
  - Server.Database.Core.Data.IQueryRepositoryFactory
  - Server.Database.Postgres.Data.PostgresAppDbContextFactory
  - Server.Services.Core.Background.Tasks.BackgroundTaskWorker
  - Server.Services.Core.AccountService
  - Server.Services.Core.Seeding.OwnerOrganizationSeeder
status: pending
related:
  - "#1399: Sync from Weekplate"
  - docs/CoreSyncTasks.md (D25, D26)
---

# The organization filter fails closed, and registration is closed by default

> **This changes security behavior. Review every background job before you deploy it.**
>
> - Code that runs without an organization used to read everything. It now reads **nothing, without an error**. A job that is
>   not reviewed can stop working silently.
> - **Self-registration stops** until the system setting `Account.OpenRegistration` is turned on.
> - A user without an organization no longer sees any organization data. Before deploying, list users without a `UserOrganizations` row
>   and assign those who need access. Only Owners are repaired automatically.

## What each product takes

| Part | ThreadIQ | Tentrie | NoCrast |
|---|---|---|---|
| Filter, system scope, worker (steps 1 to 3) | Yes | Yes | Yes |
| Health check, notifications, files, import (steps 3 and 4) | Yes | Yes | Only what it has |
| Personal access tokens and OAuth (step 3) | Yes | If it has them | No |
| Owner setup and repair (step 5) | Yes | Yes | Check its own `RootOrganizationMembershipSeeder` instead |
| Registration setting (step 6) | Yes, it shows the Register link today | Yes, it shows the Register link today | No, it has its own registration |

## Why

The filter treated an empty `VisibleOrganizationIds` as "no filter". A user without an organization has an empty set, and anonymous
`POST api/account/register` creates such a user. So anyone could register and read the files, notifications, jobs and tokens of every
organization. "No access" and "system access" must not look the same.

## Proposed change

1. **Filter.** `IOperationContext` gets `bool IsSystemScope => false;`. The filter becomes
   `IsSystemScope || VisibleOrganizationIds.Contains(e.OrganizationId)`, with null treated as empty.
2. **System scope for one unit of work.** Copy `SystemScopeOperationContext`, `IAppDbContextFactory.CreateSystemDbContext()` and
   `IQueryRepositoryFactory.CreateSystem()` with their implementations, including the test fakes. Do not add a setter to the request or
   background context: this way nothing can leak.
3. **Use `CreateSystem()`** where Core works across organizations: `BackgroundTaskWorker` (recover, claim, load),
   `BackgroundWorkerHealthCheck`, `PersonalAccessTokenValidator`, `OAuthAccessTokenValidator`, `OAuthTokenService`,
   `OAuthMaintenanceHostedService`, and the recipient's preferences and unread count in `NotificationService.SendAsync`. A task handler
   still runs in its task's organization.
4. **No silent fallbacks.** `FileService.UploadAsync` refuses an upload without an organization instead of using the root one.
   `ImportExportService` refuses an organization the user cannot see and queues the job in the session's organization.
   `ImportDataTaskHandler` throws when the session is missing; it used to mark the task Completed.
5. **Owner.** `SetupOwnerAsync` stops before creating the account when there is no root organization. Register `OwnerOrganizationSeeder` in
   `Program.cs`, after `PermissionSeeder`.
6. **Registration.** Copy `AccountSettings`, `ISettingsService.GetSystemAsync`, the seeded setting, the check in `RegisterAsync`,
   `GET api/account/registration-enabled`, and the client service, mock, `Login.razor` and `Register.razor`.
7. **Docs.** Take the "System scope" section of `OperationContext.md` and the organization paragraphs of the root `CLAUDE.md`.

No migration is needed.

## Review in each product

Look at every hosted service, task handler, seeder, webhook endpoint and anonymous endpoint that reads an `IOrganizationScoped` entity. For
each, choose one:

- **It works for one organization:** set `PrimaryOrganizationId` and `VisibleOrganizationIds` first. A task handler already has them.
- **It looks for work in all organizations:** find it with `CreateSystem()`, then do each item in a scope of its own organization.

Also check code that tests `VisibleOrganizationIds.Count == 0`, and replace `IgnoreQueryFilters()` used only to escape this filter. Keep it where
a filtered result would be wrong, as in `CoreOAuthClientQuery.DeleteAbandonedAsync`: a hidden grant there would delete a client in use.

Starting points, found by searching and **not reviewed**:

- **ThreadIQ:** the social publishing, metrics and maintenance services, `CalendarMaintenanceHostedService`,
  `MailMaintenanceHostedService`, the newsletter, traffic and marketing insight jobs, `AiChatProcessingService`, all handlers in
  `Services/App/Background/Tasks/Handlers`, and the seeders in `Services/App/Seeding`.
- **Tentrie:** `PushLogCleanupService`, `OwnerPersonSeeder`, `TentrieReferenceDataSeeder`.
- **NoCrast:** `BackgroundWorker`, `BackgroundTaskWorker`, `RootOrganizationMembershipSeeder`.

## Verification

- Copy `OrganizationQueryFilterTests`, `OrganizationIsolationTests`, `AccountServiceTests`, `OwnerSetupTests`, the new
  `BackgroundWorkerTests` and `TwoOrganizations`. Run them with PostgreSQL and check that they were not skipped.
- Run each background job once with data in two organizations, and check that it did its work, not only that it reported no error.
- Sign in as the Owner and as a user without an organization, and open the lists.

## Not covered

Users, organizations, email logs, webhooks, API keys and settings are not organization-scoped, so an administrator of one organization can still
manage those of another. That is task D26.
