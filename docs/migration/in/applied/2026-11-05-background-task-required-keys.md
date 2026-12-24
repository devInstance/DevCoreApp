---
origin: NoCrast
targets: [DevCoreApp]
scope:
  - Server.Database.Core.Models.BackgroundTasks.BackgroundTask
  - Server.Database.Core.ApplicationDbContext   # BackgroundTask relationships
  - Server.Services.Core.Background.BackgroundWorker
status: applied
related:
  - NoCrast #1260 (docs/Net10MigrationPlan.md, Phase 7b-2)
---

# Background tasks submitted without a user or organization fail to insert, so their mail is never sent

## Why

`BackgroundWorker.SubmitAsync` builds the `BackgroundTask` row with neither `CreatedById` nor (for unauthenticated flows) `OrganizationId` set, and both are required foreign keys. The insert fails; `Submit` (the path `IdentityEmailSender` uses) catches it and only logs `Failed to persist background task`. Password-reset and confirmation mail are therefore never sent, while the user is told they were.

## Current state

| Surface | Pattern | Consequence |
|---|---|---|
| `Server.Database.Core.Models.BackgroundTasks.BackgroundTask` | `public Guid CreatedById`, required FK to `UserProfiles` (`DeleteBehavior.Restrict`) | `SubmitAsync` creates the row through `GetBackgroundTaskQuery(null!)`. `CoreDatabaseObjectQuery.CreateNew()` stamps `CreatedById` only on `DatabaseEntityObject`, and `BackgroundTask` is a `DatabaseObject`, so it stays `Guid.Empty`: FK violation on every insert, authenticated or not. |
| `Server.Services.Core.Background.BackgroundWorker` | `task.OrganizationId = item.OrganizationId ?? Guid.Empty;` | `OrganizationId` is a required FK to `Organizations`. `IdentityEmailSender` submits without an organization (by design, see its comment), so the row points at a non-existent organization: FK violation. `OrganizationStampInterceptor` lets the empty value through for `BackgroundTask`, which only moves the failure to the database. |

## Proposed change

What NoCrast did (each change in a `#region project-specific NoCrast` fence):

1. `BackgroundTask.CreatedById` becomes `Guid?` and `CreatedBy` `UserProfile?`; the relationship stays `Restrict` but optional. Nothing sets it today; a submitter's profile could be carried on `BackgroundRequestItem` later.
2. In `BackgroundWorker.SubmitAsync`, a submission without an organization is assigned the root organization (the parentless one with the lowest `SortOrder`), and the insert is refused with a clear message if none is seeded:

```csharp
task.OrganizationId = item.OrganizationId is { } organizationId && organizationId != Guid.Empty
    ? organizationId
    : await repository.GetOrganizationsQuery(null!)
        .ByParentId(null)
        .Select()
        .OrderBy(o => o.SortOrder)
        .Select(o => o.Id)
        .FirstOrDefaultAsync();
if (task.OrganizationId == Guid.Empty)
{
    throw new InvalidOperationException("No organization for the background task: the root organization is not seeded.");
}
```

For DevCoreApp, with organizations live, the root may be the wrong scope for a tenant-specific task. An alternative is making `OrganizationId` nullable for `BackgroundTask` and teaching the query filter to treat null as unscoped. Either way, the current state cannot persist an unscoped task.

## Affected shared surface

- `Server.Database.Core.Models.BackgroundTasks.BackgroundTask` (and its relationship in `ApplicationDbContext`; needs a migration).
- `Server.Services.Core.Background.BackgroundWorker`.

## Verification

A database-backed test that calls `BackgroundWorker.SubmitAsync` with an `EmailRequest` and no `OrganizationId` (as `IdentityEmailSender` does), then reads the `BackgroundTask` and `EmailLog` rows back. Before the change it throws a foreign-key violation (or, through `Submit`, logs it and writes nothing). NoCrast's version is `BackgroundWorkerTests` in `tests/Server/Api/Core/Services`.
