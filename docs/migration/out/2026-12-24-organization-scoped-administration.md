---
origin: DevCoreApp
targets: [ThreadIQ, Tentrie]
scope:
  - Server.Database.Core.Data.OrganizationFilter
  - Server.Database.Core.Models.Base.IOptionallyOrganizationScoped
  - Server.Database.Core.Models.EmailLog
  - Server.Services.Core.Authentication.AdminScope
  - Server.Services.Core.UserAdmin.UserAccessGuard
  - Server.Services.Core.UserAdmin.UserProfileService
  - Server.Services.Core.Organizations.OrganizationService
  - Server.Services.Core.Background.BackgroundUserSession
  - the email log, webhook, API key, feature flag, setting, role, job and audit log admin services
status: pending
related:
  - docs/CoreSyncTasks.md (D26)
  - 2026-12-24-organization-filter-fails-closed.md (apply first)
---

# Administrators manage only their own organizations

> **Before you deploy**
>
> - **Check who has the root organization with its children.** Only they are *system administrators* now: they manage roles, system
>   settings, second root organizations and rows without an organization. An Owner or Admin assigned to the root *without* children, or to
>   another organization, loses these pages. `OwnerOrganizationSeeder` repairs only an Owner with no organization at all.
> - **There is a migration.** Generate it in each product with `dotnet ef`; do not copy ours.
> - **Webhooks without an organization still get every event.** One with an organization now gets only its own.

This query lists the system administrators. If a product has several root organizations, the first by `SortOrder`, then `CreateDate`, counts.

```sql
SELECT u."Email" FROM "UserOrganizations" uo JOIN "AspNetUsers" u ON u."Id" = uo."UserId"
WHERE uo."Scope" = 1 AND uo."OrganizationId" =
  (SELECT "Id" FROM "Organizations" WHERE "ParentId" IS NULL ORDER BY "SortOrder", "CreateDate" LIMIT 1);
```

## Why

Admin services checked permissions but not organizations. An administrator of one organization could change the users of another, set their
passwords, assign themselves anywhere, grant themselves Owner, and read reset links in every email log.

## Proposed change

1. **Database.** Copy `OrganizationFilter`, `OrganizationFilterExtensions` and `IOptionallyOrganizationScoped`. Put the interface on `ApiKey`,
   `WebhookSubscription`, `FeatureFlag`, `Setting`, `AuditLog` and `EmailLog`, and add `OfOrganizations` to their queries and to those for
   users, organizations and webhook deliveries. `AuditInterceptor` takes the organization from the new interface too.
2. **Migration.** `EmailLog` gets a nullable `OrganizationId` with a foreign key (`SetNull`). Run
   `dotnet ef migrations add AddEmailLogOrganization`. Expect one column, one index and one foreign key. **Existing rows stay without an
   organization**, so only system administrators see them: the old data does not say reliably whose they are.
3. **Scope and guard.** Copy `IAdminScope`/`AdminScope` and `IUserAccessGuard`/`UserAccessGuard`. `[BlazorService]` registers them. The rules are
   in `docs/OperationContext.md`, "Administration scope".
4. **Services.** Take the admin services listed above, `WebhookDispatcher`, `BackgroundWorker`, and `EmailTemplateName.GivesAccountAccess`.
   Their constructors changed.
5. **Changed interfaces.** `IUserProfileService.GetAvailableRoles()` is now `GetAvailableRolesAsync()`. `IOrganizationContextResolver` has
   `InvalidateAll()`. `CurrentUserItem` has `IsSystemAdministrator`.
6. **Background import.** Copy `IBackgroundUserSession`/`BackgroundUserSession` and the call in `ImportDataTaskHandler`. Without it, every user row
   of a large import is refused, because a background task has no permissions.
7. **Client.** Take `NavMenu`, `SettingsPage`, `OrganizationIndex` (the tree starts at the user's own organizations) and `EditUser`.
8. **Mocks and docs.** Take `AdminScopeMock` (`CurrentUserService` needs it in `ServiceMocks`), the two changed mocks, and the doc changes.

## Decisions

- A user of several organizations can be renamed, and assigned within the visible ones, by an administrator of any of them. Email, password,
  role, overrides, deletion and the invitation link need an administrator of **all** of them.
- The text of invitation, confirmation and reset emails is shown to system administrators only.

## Review in each product

- **Product admin pages.** Look for services under `App/` that read users, organizations or the entities in step 1. Add `OfOrganizations`, or 404
  is not guaranteed there.
- **Product entities with an optional organization.** They have the same gap. Give them `IOptionallyOrganizationScoped`.
- **Product code that calls `IUserProfileService` or another admin service** from a job, a webhook or an anonymous endpoint. It is refused now.
- **Product email templates that contain a sign-in link or code.** Add them to `EmailTemplateName.GivesAccountAccess`.
- **Fences** in the files above. A fenced copy of an admin service does not get the fix by itself.

## Verification

- Copy `AdminWorld`, `UserAdministrationTests`, `OrganizationAdministrationTests` and `RecordAdministrationTests`. Run them with PostgreSQL and
  check that they were not skipped.
- Build with `-c ServiceMocks`.
- With two organizations, sign in as an Admin of one. Open Users, Organizations, Email Log and Settings, then open a user of the other
  organization by ID and expect 404. Sign in as the Owner and check that everything is there.

## Not covered

- "Email already exists" and "code already exists" still reveal that a value is used in another organization, because both are unique in the
  whole database.
- `AuditLogs` rows written before this change can contain the text of queued emails, with links in it. New rows do not. Removing the old values
  needs raw SQL, which each product decides for itself.
