---
origin: ThreadIQ
targets: [DevCoreApp]
scope:
  - Server.Database.Core.Models.Organization               # + Location, ContactPerson, ContactPhone, ContactEmail
  - Server.Database.Core.Data.Decorators.OrganizationDecorators
  - Server.Services.Core.Organizations.OrganizationService
  - Shared.Model.Core.Organizations.OrganizationItem
  - Client.Desktop.Core.UI.Pages.Admin.Organizations.*     # OrganizationIndex, OrganizationDetail
  - Client.Desktop.Core.UI.Pages.Admin.OrganizationTreePage   # removed
status: applied
change: "ThreadIQ fa3c274"
---

# Organization contact fields, and list + detail pages instead of the tree page

_Written at the hub on 2026-12-24 from ThreadIQ's code, where the pages are fenced as a deviation._

## Why

The hub decided on 2026-12-24 to take ThreadIQ's pages ([CoreSyncTasks.md](../../../CoreSyncTasks.md), decision 2).

## Proposed change

1. Four optional columns on `Organization`, with a migration.
2. Port both pages without their fences and delete `OrganizationTreePage`. Keep its route working.
3. Leave out product parts, such as AI provider settings.

ThreadIQ can drop its four whole-file fences once it takes this version.
