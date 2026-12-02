---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - CLAUDE.md (root): Naming Conventions, Things To Never Do
  - Client.Desktop CLAUDE.md: new section "Calling services from a page"
  - Client.Mobile CLAUDE.md: pointer to that section
  - Shared Core files that declare more than one type (listed below)
  - Client.Desktop.Core.UI.Pages.Admin.* (pages that check Host.IsError or call services back to back)
status: pending
related:
  - Tentrie #1298 (feature/1298-tentrie-redesign): code review of the Stage 1 pages and services
---

# One type per file, and success work inside the service-call handler

## Why

A code review of Tentrie's product code raised two conventions. The template neither states nor
follows them, so every fork copies the old habits from `Core`:

1. **One type per file.** Files such as `ReportServices.cs` held `IReportService`,
   `ReportService`, `IDashboardService` and `DashboardService`. Each class, interface, record and
   struct belongs in its own file named after it. An enum is the only exception: it may sit with
   the type that owns it.
2. **Page service calls.** Pages captured a result in a local and checked
   `Host.IsError || result == null` after the call. `ServiceReadAsync` / `ServiceSubmitAsync`
   never run the success handler on failure, so the check is dead code and the success work
   belongs in the handler. Pages also made several `await Host.ServiceReadAsync(...)` calls in a
   row where one `Host.BeginServiceCall()...ExecuteAsync()` chain does it.

Tentrie fixed its `App/` code and added the rules to its instruction files. The shared files
(`CLAUDE.md` files and `Core/`) need the same change in DevCoreApp, so every fork gets it on the
next fan-out and nobody repeats the patterns from the template.

## Current state

| Surface | Pattern | Consequence |
| --- | --- | --- |
| Root `CLAUDE.md` | No file-layout rule | Agents and people group related types into one file |
| Desktop `CLAUDE.md` | Says only "call it through `IServiceExecutionHost`" | Nothing says where success work goes or how to batch calls |
| `Core` files listed below | Two or more top-level types per file | They break rule 1 and serve as the example forks copy |
| `Core/UI/Pages/Admin` pages | `if (!Host.IsError) ...` after a call; back-to-back `ServiceReadAsync` | Dead checks; separate calls where one chain belongs |

## Toolkit behavior (verified against DevInstance.BlazorToolkit 10.7.0)

A small console probe with a fake `IServiceExecutionHost` confirmed:

- `ServiceReadAsync(handler, success, ..., sucessAsync, error, ...)`: on failure, neither `success`
  nor `sucessAsync` runs, and `IsError` / `ErrorMessage` are set. On success, `success` runs first
  and then `sucessAsync`. The parameter really is spelled `sucessAsync`.
- `BeginServiceCall().DispatchCall(...).DispatchCall(...).ExecuteAsync()` runs the calls **in
  order**, and each success handler runs before the next call starts. A later call's lambda can
  therefore use what an earlier handler set. The first failure stops the chain and sets the error.
  `ExecuteAsync()` returns `Task<bool>`, which is `true` only if every call worked.

## Proposed change

### 1. Instruction files (copy verbatim, adjust the product name)

Root `CLAUDE.md`, at the end of **Naming Conventions**:

```markdown
- **One type per file.** Every top-level class, interface, record and struct gets its own `.cs`
  file named after the type: `IReportService.cs`, `ReportService.cs`, `IDashboardService.cs` and
  `DashboardService.cs` are four files, never one `ReportServices.cs`. That holds for DTOs and
  request models, EF configurations (`ProjectConfiguration.cs`), query interfaces and classes,
  controllers, mocks and test helpers too. Only an enum may share a file with the type that
  owns it. Nested types stay inside their parent. Copy only the `using`s the new file needs.
```

Root `CLAUDE.md`, **Things To Never Do**:

```markdown
- Never declare two top-level classes, interfaces, records or structs in one file (enums excepted) — see [Naming Conventions](#naming-conventions)
```

Desktop `CLAUDE.md`, a new section after **Pages → client services → /api**: copy the
"Calling services from a page" section from Tentrie's
`src/Client/Tentrie.Client.Desktop/CLAUDE.md`. It covers four points:

- Success work goes in the handler. `sucessAsync:` takes work that has to be awaited. Wrapper
  helpers take an `Action done`; they don't return a `bool` for the caller to test.
- Several calls in one operation go in one `BeginServiceCall()` chain, which runs in order and
  stops at the first failure. Test the `bool` that `ExecuteAsync()` returns when something must
  follow the whole chain. A save followed by a reload is a chain.
- `Host.IsError` belongs in markup (`@if (!Host.IsError) { <LoadingState /> }`). In code it is only
  for an error-path action, never a success guard.
- A wrong/right example taken from a real commit handler.

Mobile `CLAUDE.md`: after "Pages, client services, dates and authorization follow the same rules
as Desktop", add `including "Calling services from a page" (success work in the handler, several
calls in one BeginServiceCall() chain).`

### 2. Split the shared files that hold more than one type

Each type moves to `<TypeName>.cs` in the same folder and namespace. The original file keeps the
type it is named after, or is deleted if it has none. Use Tentrie's names (sync keys without the
product prefix):

| File | Types |
| --- | --- |
| `Client.Services.Core.Api/ApiClient.cs` | `ApiClient`, `ApiClientOptions` |
| `Client.Services.Core.Auth/ApiAuthenticationStateProvider.cs` | `ICurrentUserState`, `ApiAuthenticationStateProvider` |
| `Client.Services.Core.Auth/TokenStorage.cs` | `ITokenStorage`, `BrowserTokenStorage` (file goes; both get their own) |
| `Client.Services.Core.Notifications/UnreadNotificationsMonitor.cs` | `IUnreadNotificationsMonitor`, `UnreadNotificationsMonitor` |
| `Client.Services.Core.Time/LocalTimeService.cs` | `ILocalTimeService`, `LocalTimeService` |
| `Server.Api.Core.Logging/SerilogConfiguration.cs` | `SerilogConfiguration`, `IdAutoIncrementColumnWriter` |
| `Server.Api.Core.Middleware/CorrelationIdMiddleware.cs` | `CorrelationIdMiddleware`, `CorrelationIdMiddlewareExtensions` |
| `Server.Database.Core.Data.Queries/IRolePermissionQuery.cs` | `RolePermissionGrant` (record), `IRolePermissionQuery` |
| `Server.Services.Core.Account/AccountLinkBuilder.cs` | `AccountRoutes`, `IAccountLinkBuilder`, `AccountLinkBuilder` |
| `Server.Services.Core.ApiKeys/ApiKeyPermissionSnapshotService.cs` | `IApiKeyPermissionSnapshotService`, `ApiKeyPermissionSnapshotService` |
| `Server.Services.Core.Authentication/IOrganizationContextResolver.cs` | `IOrganizationContextResolver`, `OrganizationContextResult` |
| `Server.Services.Core.Search/SearchHighlighter.cs` | `SearchHighlighter`, `SearchHighlightBuilder` |
| `Shared.Model.Core.Common/ListQuery.cs` | `ListQuery`, `DateRangeListQuery` |
| `Shared.Model.Core/EntityItem.cs` | `EntityItem`, `IntFlags`, `ItemFields`, `ItemField`, `ItemFilters`, `ItemFilter`, `ItemQueries`, `ItemQuery` |
| `Shared.Model.Core.Settings/GridProfileItem.cs` | `GridProfileItem`, `GridColumnState` |
| `Shared.Model.Core.UserAdmin/UserRequests.cs` | `CreateUserRequest`, `UpdateUserRequest`, `SetUserPasswordRequest` (file goes) |
| `Server.Services.Core.ImportExport/IExportHandler.cs`, `IImportHandler.cs`, `Shared.Model.Core.Common/PagedList.cs` | A generic and a non-generic type with one name (see Open questions) |
| tests: `Api/Core/Api/ApiContractTests.cs` | `ApiContractTests`, `ContractItem`, `ValidatedBody`, `QueryEcho`, `ContractTestController` |
| tests: `Api/Core/Api/ImportValidateBindingTests.cs` | `ImportValidateBindingTests`, `ImportValidateEchoController` |
| tests: `Api/Core/Services/TestBaseService.cs` | `TestBaseServiceEntity`, `ITestBaseServiceQuery`, `TestBaseService` |
| tests: `Database/Core/OrganizationQueryFilterTests.cs` | `TestScopedEntity`, `TestApplicationDbContext`, `TestOperationContext`, `OrganizationQueryFilterTests` |
| tests: `Shared/TestUtils/Core/IScopeManagerMock.cs` | `IScopeManagerMock`, `IScopeLogMock` |

How Tentrie did it for its `App/` code (49 files became about 300):

1. A script cut each file at top-level type boundaries (brace depth 0 under the file-scoped
   namespace). Each type kept its doc comments and attributes, and the file's header (`#nullable`,
   `using`s, `namespace`) was copied into every new file.
2. Unused `using`s were removed with IDE0005. It reports only when documentation-file generation
   is on, so the build ran with a temporary root `.editorconfig`
   (`dotnet_diagnostic.IDE0005.severity = warning`) and
   `-p:GenerateDocumentationFile=true -p:EnforceCodeStyleInBuild=true -p:NoWarn=CS1591`. The
   flagged lines were deleted. **Repeat until none are reported.** Each pass flagged only a
   fraction of them (Tentrie needed over fifteen).
3. Run `dotnet build-server shutdown` before the normal build. The Razor compiler server had kept
   stale state from the analyzer build and reported false `RZ1021` errors in unchanged `.razor`
   files.

### 3. Fix the shared admin pages

In `Client.Desktop.Core.UI.Pages.Admin`, apply the new rules to:

- **Guards on `Host.IsError` after a call:** `ApiKeysPage`, `EditRole`, `EditUser`,
  `FeatureFlagsPage`, `ImportPage`, `NewUser`, `OrganizationTreePage`, `RolesPage`, `Users`,
  `WebhooksPage`.
- **Back-to-back calls in one method:** `EditRole` (`OnInitializedAsync`, and the save that
  reloads), `EditUser` (three methods), `FeatureFlagsPage`, `ImportPage` (four calls),
  `OrganizationTreePage`, `WebhooksPage`.

`NewUser.OnInitializedAsync` already uses `BeginServiceCall()`. Its save still checks
`!Host.IsError && createdUserId != null`, so it moves into the handler too.

`ConfirmEmail.razor`'s `@if (Host.IsError && confirmation == null)` is markup and stays.

## Affected shared surface

- `CLAUDE.md` (root), `src/Client/<Product>.Client.Desktop/CLAUDE.md`,
  `src/Client/<Product>.Client.Mobile/CLAUDE.md`.
- The files in the table above. Splitting changes no namespace or type name, only the files, so
  no caller changes.
- The admin pages listed in step 3.
- Tentrie has no `project-specific` fence in any of these. A fork that has fenced code in a file
  being split keeps the fence with the type it wraps.

## Verification

1. `dotnet build <Product>.slnx`. Then `dotnet build -c ServiceMocks` for the client and server
   mocks projects, which `Debug`/`Release` don't build.
2. `dotnet test` for every test project.
3. The splitter check: no file outside `Migrations/` and `obj/` declares more than one top-level
   class, interface, record or struct.
4. `grep -rn "Host.IsError" src/Client --include=*.cs`: only error-path uses remain, each with a
   comment saying so.
5. In the running app, the admin pages still load. A failing save (e.g. a duplicate role name)
   shows the error banner and leaves the dialog open.

## Open questions

- **Generic and non-generic types with the same name** (`PagedList` / `PagedList<T>`,
  `IExportHandler` / `IExportHandler<T>`, `IImportHandler` / `IImportHandler<T>`): one file, or two
  with the generic one named `PagedList{T}.cs`? Tentrie's `App/` code has no such pair. It
  suggests `Name{T}.cs`, the common .NET convention, but the hub should decide once for all forks.
