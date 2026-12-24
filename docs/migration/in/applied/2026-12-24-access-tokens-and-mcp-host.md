---
origin: ThreadIQ
targets: [DevCoreApp]
scope:
  - Server.Database.Core.Models.PersonalAccessToken            # new entity, IOrganizationScoped
  - Server.Database.Core.ApplicationDbContext                  # DbSet + configuration
  - Server.Database.Core.Data.IQueryRepository                 # GetPersonalAccessTokenQuery
  - Server.Database.Core.Data.Queries.*PersonalAccessToken*    # interface + Core query
  - Server.Database.Core.Data.Decorators.PersonalAccessTokenDecorators
  - Server.Services.Core.AccessTokens.*                        # format, service, validator, owner verifier
  - Server.Services.Core.Authentication.PermissionClaimsTransformation   # BoundOrganization claim
  - Server.Api.Core.Mcp.*                                      # MCP host
  - Server.Api.Core.Controllers.AccessTokensController
  - Shared.Model.Core.AccessTokens.PersonalAccessTokenModels
  - Shared.Model.Core.Permissions.PermissionDefinitions        # Admin.AccessTokens.Manage
  - Client.Services.Core.AccessTokens.PersonalAccessTokenServices   # + client mock
  - Client.Desktop.Core.UI.Components.AccessTokenList
  - Client.Desktop.Core.UI.Pages.User.AccessTokens
  - Client.Desktop.Core.UI.Pages.Admin.AccessTokensAdmin
  - Server.Api.Program, appsettings.json                       # Mcp section
status: applied
change: "ThreadIQ 5d44df9 (Merged PR 34: mcp server core), read at fa3c274"
related:
  - 2026-12-16-mcp-oauth.md   # builds on this one
---

# Personal access tokens and an MCP endpoint inside the Api host

_Written at the hub on 2026-12-24 from ThreadIQ's code. ThreadIQ never sent a document for this._

## Why

AI clients work with the application through the Model Context Protocol. The host and its
authentication contain no product logic, so every fork can use them and add only its own tools.
The OAuth document cannot be applied without this one.

## Proposed change

1. **`PersonalAccessToken`**: name, 12-character display prefix, SHA-256 hash (`[AuditExclude]`), owner,
   organization, expiry, last used, revoked at/by. The token is `pat_` + 64 hex characters and is
   shown once.
2. **Validation** refuses a token that is unknown, revoked or expired, or whose owner is missing,
   locked out, or can no longer see the token's organization (`ITokenOwnerVerifier`).
3. **`BoundOrganization` claim**: `PermissionClaimsTransformation` narrows the request to the token's
   organization and its visible children. An organization the owner cannot see gives no permissions.
4. **MCP host**: `AddCoreMcpServer` / `MapCoreMcpServer` in `Program.cs`, before the WASM fallbacks. Both do
   nothing unless `Mcp:Enabled` is true; the template ships with false. Products add tools with
   `AddMcpTools<T>()`. `[Authorize(Policy = ...)]` on a tool hides it and refuses the call. One built-in tool: `whoami`.
5. **UI**: users manage their own tokens; `Admin.AccessTokens.Manage` lists and revokes other users'.
6. **Migration**: one table, generated in each repo.

Take ThreadIQ's `PermissionClaimsTransformation` change only for the bound organization. Its use of
`ApplicationDbContext` and its API-key scope handling are older than DevCoreApp's.

## Verification

Port `tests/Server/Api/Core/AccessTokens` and `tests/Server/Api/Core/Mcp`, leaving out product tools.
With `Mcp:Enabled` false, `/mcp` must not exist.
