---
origin: DevCoreApp
targets: [Tentrie, ThreadIQ]
scope:
  - Server.Database.Core.Models (RefreshToken, ApiKey, WebhookSubscription)
  - Server.Services.Core.Files, Server.Api.Core.Controllers.FileController
  - Server.Services.Core.{FeatureFlags,Mcp,OAuth,AccessTokens,ImportExport,Search,Organizations}
  - Shared.Utils.Core.SearchTokens, Server.Database.Core.Data.Queries
  - Client.Desktop.Core.UI.Pages.Admin (Organizations and every page that saves)
  - Shared.Model.Core (UserProfileItem, Organizations.OrganizationItem)
  - Server.Integrations.{Email,Calendar}
  - tests/Server/Integration, tests/Server/Api/Core
status: pending
related:
  - "#1396: Re-sync wth product project dec 2026"
  - docs/CoreSyncTasks.md — D12 to D19, D21 to D23; fork tasks E4, T7
  - docs/migration/in/applied — the documents this version came from
---

# Shared features and one security fix

## Why

DevCoreApp now has the shared features that lived in one fork. This lists where its version differs, so both forks end on the
same code.

## Security: apply first

`AuditLogs` received the hashes of refresh tokens and API keys, and **webhook signing secrets in plain text**. Add
`[AuditExclude]` to `RefreshToken.TokenHash`, `RefreshToken.ReplacedByTokenHash`, `ApiKey.KeyHash` and
`WebhookSubscription.Secret`. NoCrast needs the `RefreshToken` part too if it has the audit log.

The database trigger on `AspNetUsers` still copies password hashes; that is open as D24. This stops new copies only. Decide per installation whether to clear those values from old `AuditLogs` rows, and replace the
webhook secrets.

## What each fork needs

| Feature | Tentrie | ThreadIQ |
|---|---|---|
| Multi-word search (D12) | Has it; take the shared files | Has it; take the shared files |
| Access tokens, MCP, OAuth (D13, D14) | New. Off by default | Its own code came back; differences below |
| Feature flags on the client (D15) | New | Differences below |
| Files: thumbnails, inline content, by record (D16) | New | Differences below |
| Import column aliases (D17) | New | Take back |
| Organization pages (D18) | New: replaces `OrganizationTreePage` | Differences below |
| Mailbox and calendar (D19) | Only if the product needs it | Take back |
| Page rules, one type per file (D21) | Its own rule came back; take the split files | New |

## Differences from the original documents

1. **Files.** `{id}/content` shows only PNG, JPEG, GIF, WebP and BMP inline. Everything else is a download, because an uploaded
   HTML or SVG file would run scripts on the application's address. The thumbnail check for access runs on every request, also
   when the thumbnail is cached. Images above 50 million pixels are not decoded.
2. **MCP.** `whoami` has no `organization` field; it was always empty. The Access Tokens links show only while `Mcp:Enabled` is
   set, through the reserved feature `Mcp`. A refresh token used twice within 60 seconds is refused without ending the grant.
3. **Organization pages.** CSS classes are `app-*` instead of `tiq-*`. Product cards go into
   `DesktopExtensions.OrganizationSettings` instead of a fence. The four contact columns need a migration
   (`AddOrganizationContactFields`); ThreadIQ already has them.
4. **Blank contact fields.** `UserProfileItem.PhoneNumber`, `OrganizationItem.ContactPhone` and `.ContactEmail` turn an empty
   text into null. Before, `[Phone]` refused the empty text and **a user without a phone number could not be saved**.
5. **One type per file.** 50 shared files were split. Copy the new files and delete the old combined ones, or the build reports
   duplicate types. A generic type and its non-generic pair may share a file.
6. **Pages.** Success work moved into the `ServiceSubmitAsync` handlers. See "Calling services from a page" in the Desktop
   `CLAUDE.md`.

## Migrations

Generate them in each fork with `dotnet ef`: `AddOrganizationContactFields` and `AddAccessTokensAndMcpOAuth`. Read them: in a
fork that already has the tables they must be empty, and then they are not needed.

## Verification

- Create a webhook and sign in. `AuditLogs` rows of `WebhookSubscriptions` and `RefreshTokens` have neither the secret nor a hash.
- Upload an HTML file and open its `content` address: the browser downloads it.
- Save a user without a phone number.
- With MCP off, `/mcp` answers 404 or 405, and no Access Tokens link shows.
- Create a role with a name that exists: the dialog stays open and shows the error.
