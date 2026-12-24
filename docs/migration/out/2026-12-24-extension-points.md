---
origin: DevCoreApp
targets: [Tentrie, ThreadIQ, NoCrast]
scope:
  - Server.Api.Core.Hosting (IAppModule, AppModules), Server.Api Program
  - Client.Desktop.Core.Modules, Client.Desktop.Core.UI.Layout (MainLayout, NavMenu), Client.Desktop.Core.UI.Pages.Home
  - Shared.Model.Core.Permissions (PermissionDefinitions, PermissionSetAttribute, DefaultRolesAttribute)
  - Server.Database.Core.ApplicationDbContext, Server.Database.Core.Data.IQueryRepository
  - Server.Services.Core.Background (BackgroundRequestItem, BackgroundWorker, BackgroundTaskWorker)
  - Server.Services.Core.Appearance.AppearanceOptions
  - docs/ExtensionPoints.md
status: pending
related:
  - "#1396: Re-sync wth product project dec 2026"
  - docs/CoreSyncTasks.md — D11; fork tasks E4, T6
---

# Extension points that replace most fences

## Why

Every fork fences the same shared files to plug in its services, permissions, entities, navigation and task handlers. These
hooks make those edits unnecessary, so a later sync can replace the shared files whole.

## What each fork needs

| Fork | Apply |
|---|---|
| Tentrie, ThreadIQ | All. Take this **before** the other documents of this date |
| NoCrast | Server module, entities and queries, background tasks, and the Desktop module where its layout matches |

## Proposed change

1. Copy the shared files in `scope`. Read `docs/ExtensionPoints.md` for each hook.
2. Move the content of each fence to `App/`: `Program.cs` registrations to an `IAppModule`, permission constants to a
   `[PermissionSet]` class, `DbSet`s and model configuration to `IEntityTypeConfiguration<T>` classes, navigation, home page
   and themes to an `IDesktopModule`, task types to `BackgroundRequestType.Custom`.
3. Remove the fence. The file must then equal DevCoreApp's.
4. **Keep the permission keys and the task type names as they are.** They are stored in the database.

A handler now runs in its own scope, and its operation context is the task's organization. A handler that set its organization
itself no longer needs to.

## Verification

- `dotnet ef migrations has-pending-model-changes` reports none: moving the configuration changed nothing.
- Sign in as each role: the menu is the same as before.
- Queue one task of each product type.
