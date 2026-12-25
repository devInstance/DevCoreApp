# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

This is the root-level guide for the entire DevCoreApp solution. Project-specific conventions live next to the code: server/controller/service/mock patterns in `src/Server/Api/CLAUDE.md`, page and client patterns in `src/Client/DevCoreApp.Client.Desktop/CLAUDE.md` (and `…Client.Mobile/CLAUDE.md`).

## What Is This Project?

DevCoreApp is a reusable starter template for custom ERP and CRM applications. It provides user management, permissions, organization hierarchy, background jobs, email, notifications, and file storage out of the box. Each new project forks this template and builds domain features on top.

## Tech Stack

- .NET 10+, ASP.NET Core, Entity Framework Core, ASP.NET Identity
- Blazor **WebAssembly** clients — `Client.Desktop` (admin UI, served at `/`) and `Client.Mobile` (served at `/mobile`) — over the `/api` layer with JWT. The server renders only the first-run `/setup` page (Razor Pages). Background: [`docs/WasmMigrationPlan.md`](docs/WasmMigrationPlan.md).
- PostgreSQL (primary). SQL Server is supported but not actively developed until there is a live SQL Server client
- DevInstance.BlazorToolkit — client-side Blazor utilities (`[BlazorService]`, `IApiContext<T>`, `IServiceExecutionHost`)
- DevInstance.BlazorToolkit.Components — UI components used by Desktop (`HDataGrid`, `GridSettings`, `HSearchBar`, `SearchHighlight`, `ModelDataPager`); Mobile keeps its own copies under `Core/UI/Components/Shared`
- DevInstance.WebServiceToolkit — server-side utilities (`[WebService]`, `[QueryModel]`, `IModelItem`, `IModelList<T>`, `HandleWebRequestAsync()`, `IModelQuery<T,D>`)
- DevInstance.LogScope — scope-based logging (`IScopeManager`, `IScopeLog`)

## Build, Test, and Run Commands

The solution file is `DevInstance.DevCoreApp.slnx` (the modern `.slnx` XML format — there is no `.sln`). All commands run from the repo root.

```bash
# Restore + build the whole solution
dotnet build DevInstance.DevCoreApp.slnx

# Run everything: the API host serves Desktop at / and Mobile at /mobile (the server project
# references both clients). Needs a reachable database — see the Database/Configuration notes
# below (default: Postgres on localhost:5432, db `sample_app`). No users yet → open /setup.
dotnet run --project src/Server/Api/DevCoreApp.Server.Api.csproj

# The same with in-memory mocks on both sides — the SERVICEMOCKS symbol swaps real services for
# [BlazorServiceMock] ones in the server and in the Desktop client (any login works).
dotnet run -c ServiceMocks --project src/Server/Api/DevCoreApp.Server.Api.csproj

# Optional: a client on its own dev server against the API above (wwwroot/appsettings.Development.json
# DevServers maps the dev-server origin to the Api host; dev CORS allows these origins).
# Desktop: http://localhost:5280, Mobile: http://localhost:5290/mobile/
dotnet run --project src/Client/DevCoreApp.Client.Desktop/DevCoreApp.Client.Desktop.csproj

# Desktop UI alone on client-side mocks — no server, no database
dotnet run -c ServiceMocks --project src/Client/DevCoreApp.Client.Desktop/DevCoreApp.Client.Desktop.csproj

# Visual Studio: pick a multi-project launch profile from DevInstance.DevCoreApp.slnLaunch —
# "Api + Desktop", "Api + Mobile", "Api + Desktop + Mobile" (http) or "… (https)". They start the
# Api with its browserless "http-api"/"https-api" profile plus each client's own dev server.

# Run all tests (xUnit v3)
dotnet test DevInstance.DevCoreApp.slnx

# Run one test project
dotnet test tests/Server/Api/Api.Tests.csproj

# Run a single test (or class) by name filter
dotnet test tests/Server/Api/Api.Tests.csproj --filter "FullyQualifiedName~MyTestClass.MyTestMethod"
```

- Three build configurations exist: `Debug`, `Release`, and `ServiceMocks`. CI (`azure-pipelines-ci.yml`) builds `Release` and runs `**/tests/**/*[Tt]ests.csproj`.
  Release pipelines deploy a `v*` tag: `azure-pipelines-release.yml` (Linux, `deploy/`) or
  `deploy-iis/azure-pipelines-release.yml` (Windows). A product sets up one of them.
- **The mocks project is excluded from `Debug` and `Release`** in `DevInstance.DevCoreApp.slnx`
  (`<Build … Project="false" />`), so a whole-solution build never compiles it. Build or run with
  `-c ServiceMocks` to type-check mock code. The same holds for the client mocks
  (`mocks/Client/Client.Services.Mocks`, referenced by Desktop in `ServiceMocks`).
- The test projects, all xUnit v3: `tests/Server/Database/Core/Core.Tests.csproj` (org query
  filter, organization stamping, unit-of-work concurrency, decorators),
  `tests/Server/Api/Api.Tests.csproj` (service tests and the `/api` wire-contract
  tests; its assembly is named `DevInstance.DevCoreApp.Server.Tests`),
  `tests/Server/Integration` (services on a real PostgreSQL database built from the migrations: one
  throwaway database per test class, all skipped without a server; `DEVCOREAPP_TEST_PG` overrides the
  login), `tests/Server/Integrations/*` (mailbox and calendar adapters), and
  `tests/Client/Client.Services.Tests` (query encoding, local time, JWT handler/refresh, client
  permission policies). Shared fakes (`IScopeManagerMock`, `TimerProviderMock`)
  live in `tests/Shared/TestUtils`. (`tests/Server/WebService`, `tests/Shared/NoCrast.TestUtils`
  and `src/Client/DevCoreApp.Client` are leftover `bin/obj`-only folders, not projects.) The suite is a smoke net, not a safety
  net. Green tests are not evidence a behavior change works; build and exercise the app too.
- **Database provider is selected at runtime** via `Database:Provider` in `appsettings.json` (`Postgres` — default — or `SqlServer`), with connection strings under `ConnectionStrings:PostgresConnection` / `:SqlServerConnection`. The `Database/` solution folder splits into `Core` (provider-agnostic) plus `Postgres` and `SqlServer` projects. **Each provider owns its own `Migrations/` folder** — a schema change needs a migration in both. **SQL Server migrations are paused**, so for now that means Postgres only: see [SQL Server status](src/Server/Database/ReadMe.md#sql-server-status).
- On startup the app calls `MigrateAndSeedAsync()`: it applies pending migrations and runs every
  registered `IDataSeeder` (organizations, settings, permissions, API keys). Adding seed data means
  adding an `IDataSeeder`, not a migration insert.
- Desktop builds its own front-end assets: `Styles/app.scss` → `wwwroot/app.css` via the
  DartSassBuilder package, and `Scripts/*.ts` → `wwwroot/scripts/*.js` via a `CompileTypeScript`
  MSBuild target that shells out to `tsc` (only when a `.ts` changed; the compiled JS is committed).
  Editing a `.ts` file needs `tsc` on PATH (`npm i -g typescript`).
- After changing entities, generate the EF migrations with `dotnet ef` — see [EF Core Migrations](#ef-core-migrations). Never write migration code by hand.

### EF Core Migrations

Coding agents may create migrations, but **only by running `dotnet ef`**. Never write or edit a
migration, its `.Designer.cs`, or a `*ModelSnapshot.cs` directly. A schema change needs one
migration per provider, with the same name, run from the repo root. **SQL Server is paused** (see
[SQL Server status](src/Server/Database/ReadMe.md#sql-server-status)): until it resumes, run the commands and checks
below for Postgres only.

```bash
dotnet ef migrations add <Name> --project src/Server/Database/Postgres --startup-project src/Server/Api --context PostgresApplicationDbContext
dotnet ef migrations add <Name> --project src/Server/Database/SqlServer --startup-project src/Server/Api --context SqlServerApplicationDbContext -- --Database:Provider=SqlServer
```

1. **Before changing entities**, run `dotnet ef migrations has-pending-model-changes` with the same
   options for each provider. If one already reports changes, stop and tell the user: the new
   migration would also pick up that unrelated drift.
2. Generate the migrations, then read them. Check for unexpected drops, and for renames generated as
   drop + add (data loss).
3. If the output is wrong, undo it with `dotnet ef migrations remove` (same options), fix the entity
   or model configuration, and generate again. Do not patch the generated files.
4. If the change needs something EF cannot generate (triggers, data backfill, raw SQL), tell the
   user and let them decide; do not add it yourself.
5. If `dotnet ef` is missing or fails, report it. Do not fall back to writing the files.

### Configuration

All runtime configuration is in `src/Server/Api/appsettings*.json`. The committed
values are development placeholders (JWT secret, SMTP password) — override them via environment
variables or user secrets, never by editing the file for a real deployment.

| Section | Bound to / read by |
|---|---|
| `Database:Provider` + `ConnectionStrings:{Postgres,SqlServer}Connection` | `Program.AddDatabase` — picks the provider at startup |
| `JwtSettings` | `JwtSettings` — issuer/audience/secret, access + refresh token lifetimes (with and without "Stay logged in") |
| `BackgroundTasks` | `BackgroundTaskSettings` — concurrency, polling, retry backoff, stuck-task recovery |
| `HealthEndpoints` | `HealthEndpointSettings` / `HealthEndpointAccess` — header + shared secret gating `/health/ready` |
| `EmailConfiguration` | `Program.AddEmailProvider` — `Provider` picks `MailKit` (SMTP, default) or `Ses` (Amazon SES API, AWS-role credentials; [`docs/AmazonSes.md`](docs/AmazonSes.md)) |
| `StorageConfiguration` | `Program.AddFileStorage` — `Provider` picks `Local` (disk, `BasePath`, never under `wwwroot`) or `S3` (`BucketName`, `Region`, AWS-role credentials) |
| `DataProtection:ApplicationName` | `Program` — only for an install that already has protected data under another name; the key ring is in the `DataProtectionKeys` table |
| `Mcp` | `AddCoreMcpServer` — MCP endpoint for AI clients and its OAuth sign-in, both off by default ([`docs/Mcp.md`](docs/Mcp.md)) |
| `Languages` | `SupportedLanguages`: what users can choose besides English; also in both clients' `wwwroot/appsettings.json` ([`docs/Localization.md`](docs/Localization.md)) |
| `Serilog` / `Logging` | log level overrides (the sinks themselves are code — see Hosting) |

Anything tunable at *runtime* (storage limits, feature flags) lives in the `Settings` /
`FeatureFlags` tables instead — see [`docs/Settings.md`](docs/Settings.md) and
[`docs/FeatureFlags.md`](docs/FeatureFlags.md).

## Solution Structure

Folder names on disk are short; **assembly/namespace names are long**. The root namespace for
everything is `DevInstance.DevCoreApp.{Server|Shared|Client}...` — that prefix is what forks
rename, and what the migration "sync key" strips (see [Cross-Project Sync](#cross-project-sync-migration-inout)).

Inside each project, `Core/` holds shared template code and `App/` holds product code — see
[Shared Core vs Product Code](#shared-core-vs-product-code) for the rules.

```
DevCoreApp/
├── src/
│   ├── Client/
│   │   ├── DevCoreApp.Client.Desktop/  # Blazor WASM admin UI (replaces the Blazor Server UI)
│   │   │   ├── Core/UI/{Layout,Components,Pages}/
│   │   │   └── Program.cs, UI/App.razor, _Imports.razor, Styles/, Scripts/  # host shell
│   │   ├── DevCoreApp.Client.Mobile/   # Blazor WASM PWA (field users)
│   │   └── Client.Services/Core/    # → …Client.Services.Core — shared by both clients:
│   │                                #   Api/ (IApiContext base, query encoding), Auth/ (JWT store,
│   │                                #   refresh handler, AuthenticationStateProvider), Time/, Me/, …
│   ├── Server/
│   │   ├── Api/                     # → DevCoreApp.Server.Api (API + SignalR + client host)
│   │   │   ├── Core/{Controllers,Health,Hosting,Hubs,Identity,Logging,Middleware}/
│   │   │   ├── Core/Pages/          # Razor Pages: /setup (first-run owner), /Error — nothing else
│   │   │   └── Program.cs, appsettings*.json   # host shell
│   │   ├── Services/                # → DevCoreApp.Server.Services (business logic, auth, background)
│   │   │   ├── Core/<Feature>/      # ApiKeys, Authentication, Background, ImportExport, …
│   │   │   └── BaseService.cs, ICRUDService.cs     # host shell, no marker
│   │   ├── Database/
│   │   │   ├── Core/                # Provider-agnostic: entities, queries, decorators, interceptors
│   │   │   │                        #   already the shared root — no second Core (see Rule 3)
│   │   │   ├── Postgres/            # PostgresApplicationDbContext + its own Migrations/
│   │   │   └── SqlServer/           # SqlServerApplicationDbContext + its own Migrations/
│   │   ├── Email/                   # Processor (abstraction) + MailKit / Ses / SendGrid / Smtp providers
│   │   ├── Integrations/            # Mailbox + calendar libraries (Abstractions + Graph); not wired into the host
│   │   └── Storage/                 # Processor (abstraction) + Local / S3 providers
│   │                                #   each: Core/ + ConfigurationExtensions.cs at the root
│   └── Shared/
│       ├── Model/Core/<Feature>/    # ViewModels/DTOs → DevCoreApp.Shared.Model.Core.<Feature>
│       └── Utils/Core/              # Shared helpers (ITimeProvider, etc.)
├── mocks/Server/Services.Mocks/Core/  # [BlazorServiceMock] services for UI development
├── tests/                            # Mirrors src/ (xUnit v3 — see Build, Test, and Run Commands)
└── docs/
```

**There is no separate Worker process.** Background jobs run in-process inside the Api host as a
hosted service — see [Background Jobs](#background-jobs).

## Dependency Rules — Do Not Violate

```
Shared.Model / Shared.Utils    ← Referenced by everything. No project dependencies.
Database.Core                  ← References: Shared
Database.Postgres/.SqlServer   ← References: Database.Core
Email.* / Storage.*            ← References: Shared    (Processor = abstraction, rest = providers)
Integrations.*                 ← No project references except Graph → its Abstractions; a product references them from Server.Services
Server.Services                 ← References: Database.Core + both providers, Email, Storage, Shared
Server.Api               ← References: Server.Services (+ Services.Mocks in ServiceMocks config),
                                 Client.Desktop + Client.Mobile (build-time only: hosts their static assets)
Client.Services                ← References: Shared
Client.Desktop / Client.Mobile ← References: Client.Services, Shared
```

**Hard rules:**
- Client and Client.Services NEVER reference Database or any Server project
- Database NEVER references Server.Services, Server.Api, or ASP.NET Core HTTP abstractions
- Server.Api NEVER references Database directly — always through Server.Services
- Server.Api references the client projects only to host their files — never use a client type in server code
- Provider-specific EF code stays in `Database/Postgres` or `Database/SqlServer`; anything
  provider-agnostic belongs in `Database/Core`

## Hosting & Request Entry Points

Everything is one host: `src/Server/Api/Program.cs` (worth reading before
touching startup). It serves four kinds of traffic, each with a different auth path:

| Entry point | Wiring | Auth |
|---|---|---|
| WASM clients (Desktop `/`, Mobile `/mobile`) | `MapStaticAssets()` + `MapWasmClients()` (index.html fallbacks) | none (static files); the apps call `/api` |
| Razor Pages (`Core/Pages`: `/setup`, `/Error`) | `MapRazorPages()` | anonymous; `/setup` 404s once any user exists |
| REST API (`Core/Controllers/**`) | `MapControllers()` | JWT bearer, or `X-Api-Key` |
| SignalR (`Core/Hubs/NotificationHub`) | `MapHub<NotificationHub>("/hubs/notifications")` | JWT via `?access_token=` |
| Health | `MapHealthChecks("/health")`, `/health/ready` | `HealthEndpointAccess` gate |

**Auth scheme selection is dynamic.** The default scheme is a policy scheme named `"Smart"` whose
`ForwardDefaultSelector` picks per request: `Authorization: Bearer …` or `/hubs` with
`?access_token=` → JWT, `X-Api-Key` header → the `ApiKey` scheme, otherwise JWT (so anonymous
requests get a 401, never a login redirect). Nothing signs in with a cookie. When adding an
endpoint, do not hardcode a scheme unless you intend to bypass that selection.

**The UI is Blazor WebAssembly.** The WASM clients talk only to `/api` with JWT; every
`DateTime` on the wire is UTC and the client converts it for display (`ILocalTimeService` /
`<LocalTime>`). Client conventions: [`src/Client/DevCoreApp.Client.Desktop/CLAUDE.md`](src/Client/DevCoreApp.Client.Desktop/CLAUDE.md).
The per-operation unit of work below stays mandatory: concurrent API requests need it as much as a
Blazor Server circuit did.

Errors are shaped by `ApiExceptionHandler` (registered via `AddExceptionHandler<T>`): JSON for API
paths, falling through to the `/Error` page for the rest.

**Logging pipeline.** `SerilogConfiguration.ConfigureSerilog` replaces the default provider before
anything else is registered: Console in Development, a Serilog **PostgreSQL sink writing to the
`ApplicationLogs` table** in Production (skipped when there is no Postgres connection string; the
table is not auto-created). Application code never touches Serilog — it writes through LogScope, and
the chain is `IScopeLog` → `ILogger` → Serilog. `UseCorrelationId()` runs before
`UseSerilogRequestLogging()` and puts one id into `HttpContext.Items["CorrelationId"]`, the Serilog
`CorrelationId` column, the error JSON, and `IOperationContext.CorrelationId` — it is the join key
across all four.

## Shared Core vs Product Code

DevCoreApp is a **template**. Downstream products (**ThreadIQ**, **Tentrie**, **NoCrast**, …) are forks of it. NoCrast takes only [a subset of Core](docs/migration/README.md#hub-and-spoke). To keep shared template code updatable across all forks, every file sits in an unambiguous *shared* or *product* location. Six rules define it.

**Rule 1 — the marker is the first segment under the project root namespace.**

```
<ProjectRootNamespace>.Core.<rest>     shared / template code
<ProjectRootNamespace>.App.<feature>   product-specific code
```

The folder layout mirrors the namespace exactly — `<ProjectDir>/Core/<rest>`:

| File | Namespace |
|---|---|
| `src/Server/Services/Core/ApiKeys/ApiKeyAdminService.cs` | `…Server.Services.Core.ApiKeys` |
| `src/Server/Api/Core/Controllers/FileController.cs` | `…Server.Api.Core.Controllers` |
| `src/Client/DevCoreApp.Client.Desktop/Core/UI/Pages/Admin/Users.razor` | `…Client.Desktop.Core.UI.Pages.Admin` |
| `src/Shared/Model/Core/ApiKeys/ApiKeyItem.cs` | `…Shared.Model.Core.ApiKeys` |
| `src/Server/Services/App/Jobs/JobService.cs` | `…Server.Services.App.Jobs` |

The split uses **namespaces + folders inside the existing assemblies** — no new `.csproj`, the dependency graph is unchanged. Assembly identity (`<RootNamespace>` / `<AssemblyName>`) never gains a `Core` segment.

**Rule 2 — files directly at a project root keep the root namespace and get no marker.** These are the host/entry/shell files the framework or convention pins in place. They are shared surface by definition; a fork that must change one fences it (Rule 6) instead of moving it.

```
Server.Api/   Program.cs, appsettings*.json, wwwroot/
Server.Services/     BaseService.cs, ICRUDService.cs
Client.Desktop/     Program.cs, UI/App.razor, _Imports.razor, wwwroot/, Styles/, Scripts/
Client.Mobile/      Program.cs, UI/App.razor, _Imports.razor, wwwroot/
Email/*, Storage/*  ConfigurationExtensions.cs
```

Note `_Imports.razor` lives at each **client project root**, not in `UI/`. A `_Imports.razor` only cascades to its own folder and below, so from `UI/` it would not reach the components under `Core/UI/`.

**No type may share its name with a marker namespace.** `App` is a namespace under every project
root, so a type named `App` in that same root namespace is `CS0101: the namespace already contains
a definition for 'App'`. Both Blazor clients would otherwise trip this, because a Blazor root
component is a type named `App`:

- **The root shell lives in `UI/`, in both clients** — `Client.Desktop/UI/App.razor` and
  `Client.Mobile/UI/App.razor`. That is why the shell is *not* at the project root even though
  Rule 2 would otherwise put it there.
- **Reference it qualified** — `builder.RootComponents.Add<UI.App>("#app")`. A bare `App` from the project root namespace binds
  to the *namespace* and fails as `CS0118: 'App' is a namespace but is used like a type` the moment
  any fork puts a file under `App/`.

DevCoreApp cannot catch a regression here by building, because its own `App/` folders are empty. To
check, drop a throwaway `namespace <RootNs>.App; internal class Probe { }` into
`Client.Desktop/App/` and `Client.Mobile/App/`, build the solution, and delete it.

**Rule 3 — `Database/Core` is exempt.** That project already *is* the shared root — do **not** double it to `Core.Core`. Shared code keeps `Server.Database.Core.<...>` as-is; product entities go under `Server.Database.Core.App.Models.<Entity>`. The `Postgres`/`SqlServer` provider projects are untouched by this split (they hold provider plumbing plus generated migrations).

**Rule 4 — the operative sync rule is `.App.`, not `Core`.** A file is *local* if and only if its namespace contains an `.App.` segment. Everything else is shared surface. This is why Rules 2 and 3 can omit the marker without breaking anything — `Core` is a locator convenience, not the source of truth.

**Rule 5 — sync key.** A file's cross-repo identity is its namespace with the `DevInstance.{Product}` prefix stripped (e.g. `Server.Database.Core.Models.ApiKey`, `Server.Services.Core.ApiKeys.ApiKeyAdminService`). Files with the same sync key and no `.App.` segment are the *same shared surface* and must stay in lockstep across DevCoreApp/ThreadIQ/Tentrie, and NoCrast for the parts it has.

**Rule 6** is the deviation fence, below.

Each project that can host product code carries an empty `App/` folder marking where it goes. Leaf projects without one (the `Email/*` and `Storage/*` providers) create `App/` on first use.

### Rule 6 — marking project-specific deviations

When a fork must edit a **shared (`Core`) file in place** (the change can't go in an `App/` file), fence it so upstream updates don't overwrite it and it never gets ported back:

```csharp
#region project-specific Tentrie: <reason>
... deviating code ...
#endregion
```

`project-specific` is the greppable keyword. `#region` is C#-only; non-C# shared files use the same keyword with a matching close in their comment syntax:

- Razor: `@* project-specific Tentrie: reason *@` … `@* /project-specific *@`
- JSON: `// project-specific …` … `// /project-specific`
- SQL: `-- project-specific …` … `-- /project-specific`
- XML / `.csproj`: `<!-- project-specific … -->` … `<!-- /project-specific -->`

Shared-ness is expressed by *location* (`Core/`), so the tag only ever marks the **exception** — a local override inside shared code.

**A fence marks a region, not a file.** If a fork ends up wrapping a whole shared file — or
replacing one shared file with a differently shaped set of files — that is not a deviation inside
shared code, it is product code sitting in the wrong folder. Move it to `App/` and, if the upstream
original is genuinely obsolete, send the replacement to the hub as its own instruction doc so the
decision is made once for everyone. A whole-file fence left in `Core/` reads to the next fan-out as
"shared surface, do not touch", which is exactly the wrong signal.

## Cross-Project Sync (migration in/out)

Fixes to shared `Core` code travel between repos as **instruction docs** under `docs/migration/`, not raw patches (each fork has a different product namespace prefix). DevCoreApp is the **hub** and canonical owner of `Core`; forks are spokes.

- **`docs/migration/in/`** — pending instruction docs authored elsewhere, to apply here. Archive to `in/applied/` and set `status: applied` once done.
- **`docs/migration/out/`** — instruction docs authored here for the other repos to consume into their `in/`.

Flow: a fork's `out` → DevCoreApp's `in` (upstream); apply to canonical `Core`; DevCoreApp's `out` → every fork's `in` (fan-out). Full workflow, naming, and template: [`docs/migration/README.md`](docs/migration/README.md).

## Feature Documentation

**This file holds only the rules that apply everywhere.** Anything that matters in one area goes into a `CLAUDE.md` in that
folder, which is loaded only when files there are read. A product describes its domain in
`src/Server/Services/App/CLAUDE.md`. State a rule once, and don't write down counts or dates that go stale.

| Guide | Read when |
|---|---|
| [`src/Server/Api/CLAUDE.md`](src/Server/Api/CLAUDE.md) | writing a service, controller, MCP tool or server mock |
| [`src/Server/Database/Core/CLAUDE.md`](src/Server/Database/Core/CLAUDE.md) | adding an entity, query or search |
| [`src/Client/DevCoreApp.Client.Desktop/CLAUDE.md`](src/Client/DevCoreApp.Client.Desktop/CLAUDE.md) | writing a page or client service |
| [`src/Client/DevCoreApp.Client.Mobile/CLAUDE.md`](src/Client/DevCoreApp.Client.Mobile/CLAUDE.md) | working on the mobile client |
| [`tests/CLAUDE.md`](tests/CLAUDE.md) | writing a test |

Deep-dive docs for individual features and subsystems live in [`docs/`](docs/):

- **[Extension points](docs/ExtensionPoints.md)** — how a product adds code without editing shared files
- [API wire contract](docs/Api.md) · [API Keys](docs/ApiKeys.md) · [Background Tasks](docs/BackgroundTasks.md) · [Email System](docs/EmailSystem.md) · [Amazon SES](docs/AmazonSes.md) · [Feature Flags](docs/FeatureFlags.md)
- [Health Checks](docs/HealthChecks.md) · [Operation Context](docs/OperationContext.md) · [Settings](docs/Settings.md) · [Webhooks](docs/Webhooks.md) · [Languages](docs/Localization.md)
- [MCP server and access tokens](docs/Mcp.md) · [Mailbox and calendar integrations](docs/MailCalendarIntegrations.md)
- [Deployment models and support](docs/Deployment.md) · [Core sync report](docs/CoreSyncReport.md) and [tasks](docs/CoreSyncTasks.md) — fork comparison of 2026-12-24
- [Specification](docs/Specification.md) — overall product spec

Subsystem guides also live next to the code: [`src/Server/Database/UnitOfWork.md`](src/Server/Database/UnitOfWork.md), [`src/Server/Storage/FileStorage.md`](src/Server/Storage/FileStorage.md), [`src/Server/Services/Core/ImportExport/ImportExport.md`](src/Server/Services/Core/ImportExport/ImportExport.md), [`src/Client/DevCoreApp.Client.Desktop/Core/UI/Components/HDataGrid.md`](src/Client/DevCoreApp.Client.Desktop/Core/UI/Components/HDataGrid.md) and the end-to-end feature guide [`src/Server/Api/CONTRIBUTING.md`](src/Server/Api/CONTRIBUTING.md).

## Naming Conventions

- **PascalCase everywhere** — tables, columns, classes, properties, DTOs. No underscores.
- **ViewModels:** `{Entity}Item` (e.g., `UserProfileItem`, `InvoiceItem`)
- **Service interface:** `I{Entity}Service` / **Implementation:** `{Entity}Service` / **Mock:** `{Entity}ServiceMock`
- **Decorators:** `{Entity}Decorators` — extension methods `ToView()` (entity → ViewModel) and `ToRecord()` (ViewModel → entity)
- **Query classes:** `{Entity}Query` or `Core{Entity}Query`
- **Permissions:** `Module.Entity.Action` format (e.g., `Sales.Invoice.Approve`)
- ASP.NET Identity tables keep default names (`AspNetUsers`, `AspNetRoles`, etc.)
- **One type per file.** Every top-level class, interface, record and struct gets its own `.cs`
  file named after the type: `IReportService.cs`, `ReportService.cs`, `IDashboardService.cs` and
  `DashboardService.cs` are four files, never one `ReportServices.cs`. That holds for DTOs and
  request models, EF configurations (`ProjectConfiguration.cs`), query interfaces and classes,
  controllers, mocks and test helpers too. Only an enum may share a file with the type that
  owns it, and `X<T>` with a non-generic `X`. Nested types stay inside their parent. Copy only the
  `using`s the new file needs.

## Entity Base Classes

All entities inherit from one of three base classes in `Database/Core/Models/Base/`:

```
DatabaseBaseObject
├── Id (Guid) — internal PK, never exposed to client

DatabaseObject : DatabaseBaseObject
├── PublicId (string) — client-facing ID, generated via IdGenerator.New()
├── CreateDate (DateTime)
├── UpdateDate (DateTime)
└── IsActive (bool, default true)

DatabaseEntityObject : DatabaseObject
├── CreatedById / CreatedBy (→ UserProfile)
└── UpdatedById / UpdatedBy (→ UserProfile)
```

Orthogonal to these: implement **`IOrganizationScoped`** (adds `OrganizationId`) on any business
entity that must be caught by the organization global query filter.

- **Use `DatabaseBaseObject`** for infrastructure tables (AuditLogs, Settings)
- **Use `DatabaseObject`** for entities exposed via API but without user tracking
- **Use `DatabaseEntityObject`** for business entities that track who created/modified them

**The `Id` (Guid) never leaves the server.** APIs use `PublicId`. Decorators map `PublicId` → `IModelItem.Id` on ViewModels.

## Data Access Pattern

Services NEVER call `DbContext` directly. All data access goes through query classes.

**Per-operation unit of work.** Introduced for Blazor Server, where a circuit shares ONE DI scope
and concurrently initializing components ran two operations on one context → EF/Npgsql throw
*"A second operation was started on this context instance"* / *"Connection is not open"*. It stays
the rule with the API: a request that fans out (parallel service calls, background work) hits the
same failure on a shared context. The fix: each service method opens its **own** short-lived context
from a factory. Inject `IQueryRepositoryFactory` (exposed as `BaseService.RepositoryFactory`) and
open one unit of work per method:

```
Service method
  → await using var repo = RepositoryFactory.Create();   // owns a fresh short-lived context
    → repo.Get{Entity}Query(AuthorizationContext.CurrentProfile)
      → returns query class implementing IModelQuery<T,D>
        → supports .Top(), .Page(), .Search(), .Sort() via IQPageable, IQSearchable, IQSortable
```

- **One `repo` per public method** — every query in the method shares it, so read → create →
  `SaveChangesAsync` stays one unit of work. Private data-touching helpers take an
  `IQueryRepository repo` parameter (callers pass theirs); never open a second `repo` in a helper.
- Background workers, seeders, and auth-pipeline code that already run one operation per DI scope
  may keep the scoped `IQueryRepository`.
- Full rationale, infrastructure, and service-writing rules: [`src/Server/Database/UnitOfWork.md`](src/Server/Database/UnitOfWork.md).

**Decorators** convert between entities and ViewModels. They are extension methods, not services:
- `entity.ToView()` → returns `{Entity}Item` ViewModel
- `entity.ToRecord(dto)` → maps DTO fields onto entity

**Cross-feature queries** live in the feature that owns the primary entity. An invoice report query lives in `Database/Invoices/`, not in a separate `Reporting/` folder.

## Organization Hierarchy & Data Scoping

Data is scoped by **Organization**, not by Tenant. `Tenant` is a thin deployment-level record (one per database — license, plan, subdomain). `Organization` is a hierarchical tree for data isolation.

```
Tenant: "Acme Corp"
  └── Root Org: Acme Corp
        ├── East Region
        │   ├── New York Office
        │   └── Boston Office
        └── West Region
```

**All business tables have `OrganizationId`.** EF Core global query filter automatically restricts queries to the user's visible organizations.

**Users connect to organizations via `UserOrganizations`:**
- `Scope = Self` → sees only that organization's data
- `Scope = WithChildren` → sees that organization + all descendants

**`IOperationContext`** provides the resolved context to the data layer:
- `UserId`, `PrimaryOrganizationId`, `VisibleOrganizationIds`, `IpAddress`, `CorrelationId`
- Two implementations, chosen by a DI factory lambda based on whether an `HttpContext` exists:
  `HttpOperationContext` (Api host — reads org values from claims) and `BackgroundOperationContext`
  (Services — mutable, populated per background job)
- Database project depends on this interface, NOT on `IHttpContextAccessor`
- **The filter fails closed.** An empty or null `VisibleOrganizationIds` returns no rows. Work across organizations
  opens its unit of work with `RepositoryFactory.CreateSystem()`, which lifts the filter for that repository only.
  Never use it to answer a user's query. Rules: [`docs/OperationContext.md`](docs/OperationContext.md#system-scope)
- `ApplicationDbContext` applies the global filter to every entity implementing `IOrganizationScoped`
  — implement that interface on new business entities to get scoping for free

**`OrganizationId` on new rows is stamped for you — do not hand-assign it.**
`OrganizationStampInterceptor` (`Database/Core/Data/`) is registered in
`ApplicationDbContext.OnConfiguring`, so it covers both the DI-scoped context and the short-lived
ones built by `IAppDbContextFactory`. On insert it fills `OrganizationId` from
`IOperationContext.PrimaryOrganizationId` for every `IOrganizationScoped` entity that has none, and
**throws when no organization can be resolved** instead of writing `Guid.Empty`. A value assigned
explicitly is left alone (a background job can still write into another org). No type is
exempt. `BackgroundWorker` puts a task submitted before sign-in (confirmation or reset mail) in the root
organization, which `OrganizationDataSeeder` always creates.

Why it is centralized: an unstamped row would match no organization, so no user could ever read it. If an insert
fails with an organization error, fix the operation context; do not work around the interceptor.

## Permissions System

ASP.NET Identity handles roles. DevCoreApp adds a permission layer on top via claims transformation.

**Flow:**
1. User logs in → Identity loads roles from `AspNetUserRoles`
2. `PermissionClaimsTransformation` (`IClaimsTransformation`) resolves role → permission mappings from `RolePermissions` table
3. Checks `UserPermissionOverrides` for per-user grants/denials
4. Injects `Permission:Module.Entity.Action` claims into `ClaimsPrincipal`
5. `[Authorize(Policy = "Sales.Invoice.Approve")]` checks for the claim

**Policies are never registered explicitly.** `PermissionPolicyProvider` (a custom
`IAuthorizationPolicyProvider`) builds a policy on demand from any policy name it is asked for, so a
new permission needs **no** `AddPolicy` call — just the constant, the seeded row, and the attribute.

**Permission keys use `Module.Entity.Action` format.** Define them as constants in
`PermissionDefinitions` (`src/Shared/Model/Core/Permissions/PermissionDefinitions.cs`), which
`PermissionSeeder` reflects over to populate the `Permissions` table:
```csharp
public static class Sales
{
    public static class Invoice
    {
        public const string View = "Sales.Invoice.View";
        public const string Approve = "Sales.Invoice.Approve";
    }
}
```

**Use permissions, not roles, for authorization checks.** `[Authorize(Roles = "Admin")]` is acceptable for broad checks, but feature-level access must use `[Authorize(Policy = "...")]`.

## Audit Logging

**Dual mechanism:**
- **EF Core `SaveChangesInterceptor`** (`Database/Core/Data/AuditInterceptor.cs`) — catches all changes through the application. Has full user context. This is the primary mechanism.
- **Database triggers** — on critical tables only. Catches changes from any source. No user context available. Currently **Postgres only**: `audit_trigger_function()` is attached to `AspNetUsers`, `Organizations`, `RolePermissions` and `UserPermissionOverrides` via `AuditTriggerExtensions` helpers in `Database/Postgres/Migrations/`. The SqlServer provider has no trigger equivalent yet.

Both write to the same `AuditLogs` table, distinguished by the `AuditSource` enum on the `Source` column (Application vs Database).

**Sensitive fields** decorated with `[AuditExclude]` are omitted from audit values (e.g., `PasswordHash`, `SecurityStamp`), and so is the value of a setting marked `IsSensitive`. The trigger function
cannot see the attribute; it has [its own list](src/Server/Database/Core/CLAUDE.md#sensitive-columns).

## Background Jobs

The worker runs **in-process** inside the Api host: `BackgroundWorker` is registered as a singleton
`AddHostedService`, and `BackgroundTaskWorker` does the claiming/execution. There is no separate
worker host project.

**The database is the source of truth.** `BackgroundWorker.SubmitAsync` persists a `BackgroundTask`
row *before* anything runs; the in-memory queue is only a local wake-up optimization, so jobs
survive process restart.

**Flow:** submit `BackgroundRequestItem` → persist `BackgroundTask` (`Queued`) → worker claims it by
atomically flipping status to `Running` → dispatches to the matching `IBackgroundTaskHandler` →
`Completed`, or a `BackgroundTaskLog` attempt row + requeue with backoff / `Failed`.

- Handlers implement `IBackgroundTaskHandler` and are registered as singletons in `Program.cs`
  (`SendEmailTaskHandler`, `ImportDataTaskHandler`, `WebhookDeliveryTaskHandler`).
- Handler code runs outside an HTTP request, so it uses `BackgroundOperationContext` rather than
  `HttpOperationContext` for `IOperationContext`.
- **`ResultReference`** links a task to its domain entity (e.g., `EmailLog:abc-123`). Domain tables
  own business state; `BackgroundTasks` owns execution state.
- Full design: [`docs/BackgroundTasks.md`](docs/BackgroundTasks.md).

## Real-Time Notifications

`NotificationHub` is a bare `[Authorize] Hub` at `/hubs/notifications` — it declares no
client-callable methods; traffic is server → browser only. Services call `INotificationHubService`
(`SendNotificationAsync` / `SendUnreadCountAsync`, which emit the `ReceiveNotification` and
`UpdateUnreadCount` client events), implemented in `Api/Core/Hubs/NotificationHubService.cs`
over `IHubContext<NotificationHub>`. **That interface is the seam** — it lets `Server.Services` push
notifications without referencing SignalR. Persistence, read state, and per-user preferences live in
`NotificationService` and the `Notifications` / `UserNotificationPreferences` tables. Browsers
connect with a JWT in `?access_token=` (see the `JwtBearerEvents` hook in `Program.cs`).

## File Storage

Provider-based file storage with local disk (default) and S3. Configuration and usage details: [`src/Server/Storage/FileStorage.md`](src/Server/Storage/FileStorage.md).

**Quick reference:** Files are uploaded via `IFileService.UploadAsync()`, metadata stored in `FileRecords` table (organization-scoped), physical files stored by `IFileStorageProvider`. `StorageConfiguration:Provider` picks the provider at startup. Runtime limits (max size, allowed types, soft-delete) are managed via the Settings table under the `Storage` category.

## Exception Handling

- Controllers use `HandleWebRequestAsync()` from WebServiceToolkit
- Use WebServiceToolkit exception types: `BadRequestException` (400), `UnauthorizedException` (401), `RecordNotFoundException` (404), `RecordConflictException` (409)
- Use `BusinessRuleException` for domain validation failures (422)
- Do NOT throw generic `Exception` or `InvalidOperationException` for expected error cases

## Feature Folder Organization

`Server.Services`, `Shared/Model`, and the Desktop client UI use **vertical slices** — group by feature,
not by technical layer:

Feature folders sit under the `Core/` (shared) or `App/` (product) marker — invoices as a
product feature of a fork would be:

```
Server.Services/App/Invoices/          InvoiceService.cs, InvoiceValidator.cs
Shared/Model/App/Invoices/            InvoiceItem.cs, InvoiceCreateRequest.cs
Client.Desktop/App/UI/Pages/…          InvoiceListPage.razor, InvoiceDetailPage.razor
Client.Services/App/Invoices/          IInvoiceService.cs, InvoiceService.cs (client side, calls /api)
Server.Api/App/Controllers/            InvoiceController.cs
```

The same feature as *shared template* code would use `Core/` in place of `App/` in each path.

**`Database/Core` is the exception**: it is grouped by kind, not by feature. Read
[`src/Server/Database/Core/CLAUDE.md`](src/Server/Database/Core/CLAUDE.md) before adding an entity or a query.

## Things To Always Do

- Run `dotnet build` before committing to verify compilation
- Use `IdGenerator.New()` for PublicId values, never `Guid.NewGuid().ToString()`
- Use `query.CreateNew()` to instantiate entities — never `new Entity { ... }` directly. The query's `CreateNew()` method sets `Id`, `PublicId`, `CreateDate`, `UpdateDate` (and other base fields) consistently via `IdGenerator` and `ITimeProvider`. The only exception is data seeders that run during database initialization.
- Use LogScope (`IScopeLog`) for logging, not `ILogger`
- Use `[AuditExclude]` on sensitive entity properties
- Implement `IOrganizationScoped` on new business entities — `OrganizationStampInterceptor` then fills `OrganizationId` on insert; do not set it by hand
- Return `ServiceActionResult<T>` from services, not raw values or exceptions
- Use `PagedList<T>` (`Shared.Model/Core/Common`, an `IModelList<T>`) for paginated responses — WebServiceToolkit's `ModelList<T>`/`ModelItem` are obsolete
- Put shared/template code under a `Core` segment and product-specific code under `App` (see [Shared Core vs Product Code](#shared-core-vs-product-code))

## Things To Never Do

- Never expose `Id` (Guid PK) to the client — use `PublicId`
- Never call `DbContext` directly from a service — use query classes
- Never share one `DbContext`/repository across operations — open a per-operation `await using var repo = RepositoryFactory.Create();` in each service method (see Data Access Pattern → [`UnitOfWork.md`](src/Server/Database/UnitOfWork.md)). Never inject the scoped `ApplicationDbContext` into a Blazor-facing service.
- Never instantiate entities directly with `new Entity { ... }` — use `query.CreateNew()` instead (seeders are the only exception)
- Never inject `DbContext` or database types into pages or controllers
- Never add ASP.NET Core HTTP dependencies to the Database project
- Never put business logic in entity classes — keep them as data models
- Never create `InputModel` classes in pages — DTOs carry validation attributes
- Never bypass the organization scoping filter for a user's request. System work that must span organizations uses `RepositoryFactory.CreateSystem()`, not `IgnoreQueryFilters()`
- Never use `ILogger` / `LogInformation` — use `IScopeLog` from DevInstance.LogScope
- Never write or edit EF Core migration code (migrations, `.Designer.cs`, model snapshots) by hand — generate it with `dotnet ef` (see [EF Core Migrations](#ef-core-migrations))
- Never declare two top-level classes, interfaces, records or structs in one file (enums excepted) — see [Naming Conventions](#naming-conventions)
- Never edit shared `Core` code in place for a product-only change without fencing it in a `#region project-specific <Product>:` block (or the non-C# equivalent) — see [Marking project-specific deviations](#rule-6--marking-project-specific-deviations)

## Toolkit Library Reference

The two blocks below are copied unchanged from the libraries' own repositories
([BlazorToolkit](https://github.com/devInstance/BlazorToolkit/blob/master/docs/agent-instructions.md),
[WebServiceToolkit](https://github.com/devInstance/WebServiceToolkit/blob/main/docs/agent-instructions.md)).
Use them for the library API and its pitfalls. Do not edit inside the BEGIN/END markers; replace the
whole block when a package is upgraded.

**This repository's conventions take precedence.** Where the generic samples differ, do this instead:

| The blocks show | In DevCoreApp |
|---|---|
| Server services use `[WebService]` + `AddServerWebServices()` | Server services use `[BlazorService]` + `AddBlazorServices()` too (mocks: `[BlazorServiceMock]`). Nothing registers `[WebService]` classes here |
| API services return plain DTOs | Services derive from `BaseService` and return `ServiceActionResult<T>` |
| Services wrap their body in the server `ServiceUtils.HandleServiceCallAsync` | Not used; toolkit exceptions propagate to the controller |
| Actions call `this.HandleWebRequestAsync<T>(...)` | Controllers derive from `ApiControllerBase` and call `HandleServiceAsync(() => ...)`, which unwraps the result |
| `new ProductQuery(db)` in a service | `await using var repo = RepositoryFactory.Create();` then `repo.Get{Entity}Query(...)` |
| A list class per entity, `CreateList<TList, T>` | `PagedList<T>` and `PagedList.Create(...)` from `Shared.Model/Core/Common` |
| Query model with `SortBy` + `Asc`; client `.Top()/.Page()/.Sort()` | Derive from `ListQuery` (`sortBy=-CreateDate,Name`, no `asc`) and pass it with `.Query(model)` |
| The library's `.Query(model)` | Use the `Query` extension in `Client.Services/Core/Api`: it formats dates (UTC) and names the way this API expects. Don't import `DevInstance.BlazorToolkit.Http.Extensions` next to it |
| One `IApiContext<T>` registration per model, injected | Client services derive from `ApiServiceBase` and use `CallAsync(() => Api<T>("api/...")...)` |
| Pages inherit `ServiceExecutionHostComponent` | Pages take `[CascadingParameter] IServiceExecutionHost Host` from the layout and call `Host.ServiceReadAsync(...)` / `Host.ServiceSubmitAsync(...)` |

<!-- BEGIN DevInstance.BlazorToolkit (10.8.x) agent instructions
     Copy everything from this line to the END marker into the consuming app's AGENTS.md or CLAUDE.md.
     When updating, replace the whole block. Source: https://github.com/devInstance/BlazorToolkit/blob/master/docs/agent-instructions.md -->

## DevInstance.BlazorToolkit

This app uses `DevInstance.BlazorToolkit` (services, HTTP, component state, validation, offline) and optionally `DevInstance.BlazorToolkit.Components` (Bootstrap UI, `HDataGrid`). Keep both on the same version. Do not decompile the packages; use the rules below, then the full docs:

- Usage guide: https://raw.githubusercontent.com/devInstance/BlazorToolkit/master/docs/USAGE.md
- `HDataGrid`, `GridSettings`, `HSearchBar`: https://raw.githubusercontent.com/devInstance/BlazorToolkit/master/docs/components.md
- Offline stack: https://raw.githubusercontent.com/devInstance/BlazorToolkit/master/docs/offline-tools.md

### Rules

- If this project's own instructions differ from this block, follow the project's.
- Data flow: component → `ServiceReadAsync`/`ServiceSubmitAsync` → `[BlazorService]` service → `IApiContext<T>` (WASM) or repository (server). Don't use `HttpClient` in components or hand-write `isLoading`/`try-catch` around service calls.
- Service methods return `Task<ServiceActionResult<T>>` and wrap their body in `ServiceUtils`. There are two classes with that name; import the one for the host:
  - WASM: `DevInstance.BlazorToolkit.Services.Wasm` → `ServiceUtils.HandleWebApiCallAsync`
  - Server: `DevInstance.BlazorToolkit.Services.Server` → `ServiceUtils.HandleServiceCallAsync`
- Models implement `IModelItem`; list responses are your own class implementing `IModelList<T>` (`DevInstance.WebServiceToolkit.Common.Model`). Page numbers are zero-based.
- Obsolete, don't use: `ModelItem`, `ModelList<T>`, `ExecuteListAsync()`.
- These names are spelled this way in the API: `BoostrapValidationMessage`, and the `sucessAsync:` parameter (but `CallContext<T>.SuccessAsync`).

### Setup (WASM `Program.cs`)

```csharp
using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope.Extensions;  // package DevInstance.LogScope.NET
using DevInstance.LogScope.Formatters;

builder.Services.AddHttpClient("MyApp", c => c.BaseAddress = new Uri(builder.HostEnvironment.BaseAddress));
builder.Services.AddScoped<IHttpApiContextFactory>(sp =>
    new HttpApiContextFactory(sp.GetRequiredService<IHttpClientFactory>(), "MyApp", "api"));

// One registration per model: IApiContext<T> is NOT registered automatically.
builder.Services.AddScoped(sp => sp.GetRequiredService<IHttpApiContextFactory>().CreateDefault<TodoItem>("todos"));

// Required: ServiceExecutionHostComponent and the offline stack inject IScopeManager.
builder.Services.AddConsoleScopeLogging(DevInstance.LogScope.LogLevel.INFO, new DefaultFormattersOptions());

builder.Services.AddBlazorServices(); // registers the [BlazorService] classes of the CALLING assembly
```

- Server and WASM projects each call `AddBlazorServices()` and register logging. For services in another assembly use `AddBlazorServices(assembly)`.
- `[BlazorService]` is Scoped by default; `[BlazorService(ServiceLifetime.Singleton)]` changes it. A class with interfaces is registered under each interface and **not** under its own type, so inject the interface. A class without interfaces is injected directly.
- `[BlazorServiceMock]` + `AddBlazorServicesMocks()` do the same for mocks.

### Service (WASM)

```csharp
using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Http.Extensions; // Top, Page, Search, Sort, Query
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Services.Wasm;
using DevInstance.BlazorToolkit.Tools;

[BlazorService]
public class TodoService(IApiContext<TodoItem> api) : ITodoService
{
    public Task<ServiceActionResult<TodoList?>> GetItemsAsync(int top, int page, string? search) =>
        ServiceUtils.HandleWebApiCallAsync(async _ =>
        {
            var request = api.Get().Top(top).Page(page).Sort("title", true); // ?top=&page=&sortBy=&asc=
            if (!string.IsNullOrEmpty(search))
                request = request.Search(search);
            return await request.ExecuteAsync<TodoList>();
        });

    public Task<ServiceActionResult<TodoItem?>> GetAsync(string id) =>
        ServiceUtils.HandleWebApiCallAsync(async _ => await api.Get(id).ExecuteAsync());

    public Task<ServiceActionResult<TodoItem?>> AddAsync(TodoItem item) =>
        ServiceUtils.HandleWebApiCallAsync(async _ => await api.Post(item).ExecuteAsync());

    public Task<ServiceActionResult<TodoItem?>> UpdateAsync(TodoItem item) =>
        ServiceUtils.HandleWebApiCallAsync(async _ => await api.Put(item, item.Id).ExecuteAsync());

    public Task<ServiceActionResult<bool>> DeleteAsync(string id) =>
        ServiceUtils.HandleWebApiCallAsync(async _ => await api.Delete(id).ExecuteAsync<bool>()); // endpoint returns true
}
```

- `ExecuteAsync()` reads the response as `T`, `ExecuteAsync<O>()` as `O`. A successful response without a body (204) gives `default`, so `ExecuteAsync<bool>()` gives `false`. Any other body must be JSON of that type.
- `Path`, ids in `Get`/`Put`/`Delete`, and parameter names and values are URL-encoded for you (since 10.8.0). Pass plain values: calling `Uri.EscapeDataString` encodes them twice. `Path("a/b")` is one segment; use `Path("a").Path("b")`. URLs passed to `Create`, `CreateDefault` and `Url` are **not** encoded.
- Add other parameters with `.Path("x")`, `.Parameter("name", value)`, or `.Query(model)`. `.Query` skips nulls and empty strings, comma-joins arrays, and uses property names as they are unless marked `[QueryName("x")]` (`DevInstance.WebServiceToolkit.Http.Query`). Adding the same parameter twice throws.
- Start every request with `Get`/`Post`/`Put`/`Delete`. A context holds one request at a time, so don't run parallel requests on the same instance.
- `.Fragment()` is not implemented and throws.
- To return failures yourself: `ServiceActionResult<T>.Failed("message")`, `.Unauthorized()`, or for a form field `.Failed(new ServiceActionError { ErrorType = ServiceActionErrorType.Validation, PropertyName = nameof(TodoItem.Title), Message = "..." })`.

### Component

```razor
@page "/todos"
@using DevInstance.BlazorToolkit.Components
@using DevInstance.BlazorToolkit.Services
@using DevInstance.BlazorToolkit.Validators
@inherits ServiceExecutionHostComponent
@inject ITodoService Service

<ErrorMessageBanner IsError="IsError" Message="@ErrorMessage" />

<EditForm Model="newTodo" OnValidSubmit="AddAsync">
    <ServiceResultValidationEx @ref="validator" CssProviderType="BootstrapFieldCssClassProvider" />
    <InputText @bind-Value="newTodo.Title" class="form-control" />
    <BoostrapValidationMessage For="@(() => newTodo.Title)" />
    <button type="submit" class="btn btn-primary" disabled="@InProgress">Add</button>
</EditForm>

@foreach (var todo in todos?.Items ?? [])
{
    <div>@todo.Title</div>
}
<ModelDataPager List="todos" InProgress="InProgress" OnPageChanged="LoadAsync" />

@code {
    private TodoList? todos;
    private TodoItem newTodo = new();
    private ServiceResultValidationEx<BootstrapFieldCssClassProvider>? validator;

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync(); // required when overriding
        await LoadAsync(0);
    }

    private Task LoadAsync(int page) =>
        this.ServiceReadAsync(
            handler: () => Service.GetItemsAsync(10, page, null),
            success: r => todos = r,
            stateKey: nameof(todos)); // optional: reuses the prerendered result

    private Task AddAsync() =>
        this.BeginServiceCall(ServiceExecutionType.Submitting)
            .DispatchCall(
                handler: () => Service.AddAsync(newTodo),
                success: _ => newTodo = new(),
                error: errors => validator?.DisplayErrors(errors) ?? false) // true = handled, no banner
            .DispatchCall(handler: () => Service.GetItemsAsync(10, 0, null), success: r => todos = r)
            .ExecuteAsync();
}
```

- The base class provides `InProgress`, `IsReading`, `IsSubmitting`, `IsError`, `ErrorMessage`. The `this.` prefix is required: the calls are extension methods.
- For a single write use `this.ServiceSubmitAsync(handler: ..., success: ..., error: ...)`. Pass arguments by name: its parameter order differs from `ServiceReadAsync`, and it has no `stateKey`.
- Failures and exceptions don't throw to the component; they set `IsError`/`ErrorMessage`. The `error` callback isn't called for unauthorized results, which go to `ShowLogin()`.
- Chained `DispatchCall`s run in order and stop at the first failure. `ExecuteAsync(ignoreFailures: true)` runs them all. `ExecuteAsync` returns whether all succeeded.
- `stateKey` must be unique among the components on a page. It needs a concrete list class, not `ExecuteModelListAsync()`.
- Use `enableProgress: false` for background refreshes.
- Instead of inheriting, a page can use `@layout BlazorToolkitPageLayout` (Components package) with `[CascadingParameter] public IServiceExecutionHost? Host { get; set; }` and call `Host.ServiceReadAsync(...)`. The layout shows progress and errors; `stateKey` has no effect there.

### UI components (`DevInstance.BlazorToolkit.Components` package)

- `ErrorMessageBanner`, `PageProgress`, `LoadingProgress`, `DataPager`, `ModelDataPager`, `SortableHeader` need Bootstrap 5 CSS and Bootstrap Icons. `ServiceExecutionHostComponent` shares their namespace but is in the core package.
- If a component renders nothing, check for build warning `RZ10012`: a missing package or `@using` doesn't fail the build.
- For list pages prefer `HDataGrid` to a hand-written `<table>`. Read components.md (above) first. It needs the Bootstrap 5.3 JS bundle, an interactive render mode, the stylesheet `_content/DevInstance.BlazorToolkit.Components/css/blazortoolkit-components.css`, and `@using DevInstance.BlazorToolkit.Components.DataGrid` / `.Search`. It has no script tag to add.

```razor
<HDataGrid TItem="TodoItem" Data="todos" Columns="columns" IsLoading="InProgress"
           OnSort="SortAsync" OnPageChanged="LoadAsync" />
@code {
    // Field = the API's sort key. The grid only raises OnSort/OnPageChanged; your code reloads the data.
    private List<ColumnDescriptor<TodoItem>> columns = new()
    {
        new() { Field = "title", Label = "Title", ValueSelector = x => x.Title },
    };
    private Task SortAsync(HSortableHeaderSortArgs e) { /* e.SortBy, e.IsAscending */ return LoadAsync(0); }
}
```

### Offline (WASM only, opt-in)

Read offline-tools.md (above) before using `AddBlazorOffline`, `AddCacheableSource<T>` or `AddCrudSyncHandler<T>`. Easy to miss:

- Register the factory as `IHttpApiContextFactory` with a base URL, as in Setup. If only the concrete `HttpApiContextFactory` is registered, refresh and sync never reach the server and nothing throws.
- Load `_content/DevInstance.BlazorToolkit/js/blazortoolkit-db.js` and `blazortoolkit-connectivity.js` before `blazor.webassembly.js`, and call `InitializeAsync()` on `IObjectStore` and `IConnectivityService` after `builder.Build()`.
- Increase `DatabaseVersion` whenever you add a store or index.
- `SaveLocal` must keep local records that still have a pending outbox entry, or a background refresh deletes them.

<!-- END DevInstance.BlazorToolkit agent instructions -->

<!-- BEGIN DevInstance.WebServiceToolkit (10.3.x, Common 10.4.x, Database 10.0.x) agent instructions
     Copy everything from this line to the END marker into the consuming app's AGENTS.md or CLAUDE.md.
     When updating, replace the whole block. Source: https://github.com/devInstance/WebServiceToolkit/blob/main/docs/agent-instructions.md -->

## DevInstance.WebServiceToolkit

This app's ASP.NET Core API uses `DevInstance.WebServiceToolkit` (query binding, errors, service registration). It brings in `DevInstance.WebServiceToolkit.Common` (models, list envelope; the only package to reference from shared or WASM projects) and `DevInstance.WebServiceToolkit.Database` (query object interfaces). The three packages have independent version numbers. Do not decompile them; use the rules below, then the full docs:

- Usage guide, with a complete paged/searchable API: https://raw.githubusercontent.com/devInstance/WebServiceToolkit/main/docs/USAGE.md
- Query objects (EF Core example): https://raw.githubusercontent.com/devInstance/WebServiceToolkit/main/docs/database-queries.md

### Rules

- If this project's own instructions differ from this block, follow the project's.
- Request flow: controller action wrapped in `HandleWebRequestAsync` → `[WebService]` service → query object. Services return plain DTOs and **throw** toolkit exceptions for expected failures. Don't write try/catch, `NotFound()` or `BadRequest()` in actions.
- Models implement `IModelItem` (string `Id`). List responses are your own class implementing `IModelList<T>`, built with `ModelListResult.CreateList<TList, T>`.
- Page numbers are zero-based. `SortOrder` entries are `"+Name"` (ascending) or `"-Name"` (descending).
- Obsolete, don't use: `ModelItem`, `ModelList<T>`, and the one-type-argument `CreateList<T>` / `SingleItemList<T>`.
- `[QueryModel]` and `[QueryName]` ship in the Common package, but their namespace is `DevInstance.WebServiceToolkit.Http.Query`.

### Setup (`Program.cs`)

```csharp
using DevInstance.WebServiceToolkit.Controllers;
using DevInstance.WebServiceToolkit.Http.Query;
using DevInstance.WebServiceToolkit.Tools;

builder.Services.AddControllers()
    .AddWebServiceToolkitQuery()    // binds [QueryModel] classes from the query string
    .AddWebServiceToolkitErrors();  // [ApiController] validation 400s use the WebServiceError body
builder.Services.AddServerWebServices(); // registers the [WebService] classes of the CALLING assembly
```

- For services in another assembly use `AddServerWebServices(assembly)`. All are Scoped.
- A class with interfaces is registered under each interface and **not** under its own type, so inject the interface. A class without interfaces is injected directly.
- `[WebServiceMock]` + `AddServerWebServicesMocks()` do the same for mocks.

### Models (shared project, Common package only)

```csharp
using System.ComponentModel;
using DevInstance.WebServiceToolkit.Common.Model;
using DevInstance.WebServiceToolkit.Http.Query;

public class Product : IModelItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
}

public class ProductList : IModelList<Product>
{
    public int TotalCount { get; set; }
    public int PagesCount { get; set; }
    public int Page { get; set; }
    public int Count { get; set; }
    public string[] SortOrder { get; set; } = [];
    public string Search { get; set; } = string.Empty;
    public Product[] Items { get; set; } = [];
}

[QueryModel]
public class ProductListParams // ?top=10&page=0&search=blue&sortBy=Price&asc=false&categories=a,b
{
    [DefaultValue(10)] public int Top { get; set; }
    public int Page { get; set; }
    public string? Search { get; set; }
    public string? SortBy { get; set; }
    [DefaultValue(true)] public bool Asc { get; set; }
    public string[]? Categories { get; set; } // comma-separated
}
```

- `Top`, `Page`, `Search`, `SortBy`, `Asc` are the parameters BlazorToolkit's `.Top()`, `.Page()`, `.Search()`, `.Sort()` send. Keep these names. Matching ignores case; `[QueryName("x")]` renames a parameter.
- `[DefaultValue]` is converted to the property type, so `[DefaultValue(10)]` works on a `decimal` (since 10.3.4; before that it caused a 500). A property initializer works too.
- Supported: string, bool, int, long, decimal, double, Guid, DateTime, DateOnly (`yyyy-MM-dd`), TimeOnly, enums, their nullable forms, and arrays/`List<T>` of them. No nested objects.

### Service

```csharp
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions; // Paginate
using DevInstance.WebServiceToolkit.Exceptions;
using DevInstance.WebServiceToolkit.Tools;

[WebService]
public class ProductService(CatalogDbContext db) : IProductService
{
    public async Task<ProductList> GetListAsync(ProductListParams p)
    {
        if (p.Top is < 1 or > 100)
            throw new BadRequestException("top must be between 1 and 100", nameof(p.Top));

        var query = new ProductQuery(db)
            .Search(p.Search ?? string.Empty)
            .SortBy(p.SortBy ?? nameof(Product.Name), p.Asc);

        var total = await query.Clone().CountAsync(); // count before paging
        var items = await query.Clone().Paginate(p.Top, p.Page).ToArrayAsync();

        return ModelListResult.CreateList<ProductList, Product>(
            items, totalCount: total, top: p.Top, page: p.Page,
            sortOrder: [(query.IsAsc ? "+" : "-") + query.SortedBy],
            search: p.Search ?? string.Empty);
    }

    public async Task<Product> GetAsync(string id) =>
        await new ProductQuery(db).ByPublicId(id).FirstOrDefaultAsync()
        ?? throw new RecordNotFoundException(id);

    public async Task<Product> CreateAsync(Product input)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
            throw new BadRequestException("Name is required", nameof(Product.Name)); // shown on that form field

        var query = new ProductQuery(db);
        var product = query.CreateNew(); // new Product { Id = IdGenerator.New() }
        product.Name = input.Name;
        product.Price = input.Price;
        await query.AddAsync(product);
        return product;
    }

    public async Task DeleteAsync(string id) =>
        await new ProductQuery(db).RemoveAsync(await GetAsync(id));
}
```

- `ProductQuery` is a class you write per entity. It implements `IModelQuery<Product, ProductQuery>` (`CreateNew`, `AddAsync`, `UpdateAsync`, `RemoveAsync`, `Clone`), `IQPageable<ProductQuery>` (`Skip`, `Take`), `IQSearchable<ProductQuery>` (`ByPublicId`, `Search`) and `IQSortable<ProductQuery>` (`SortBy`, `SortedBy`, `IsAsc`), from `DevInstance.WebServiceToolkit.Database.Queries`. The package has no implementation and no execution methods: add `CountAsync`, `ToArrayAsync`, `FirstOrDefaultAsync` and filters yourself. Copy the shape from step 5 of USAGE.md.
- Query methods modify the instance. `Clone()` before counting and paging.
- `CreateList` doesn't page, sort or search; it only fills the envelope. Always pass `totalCount`, `top` and `page`, or it reports one page. Pass `sortOrder` and `search` too, or they are set to null.
- With no results, `CreateList` returns `Page = 0` and `PagesCount = 0` (Common before 10.4.1 returned `Page = -1`).
- Don't use `useSearchMarkup: true`: it writes `<mark>` tags into the item objects, including tracked EF entities. For highlights implement `IModelListHighlights` on the list class (USAGE.md, step 9).

### Controller

```csharp
using DevInstance.WebServiceToolkit.Controllers;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/products")]
public class ProductsController(IProductService service) : ControllerBase
{
    [HttpGet]
    public Task<ActionResult<ProductList>> GetList([FromQuery] ProductListParams p) =>
        this.HandleWebRequestAsync<ProductList>(async () => Ok(await service.GetListAsync(p)));

    [HttpGet("{id}")]
    public Task<ActionResult<Product>> Get(string id) =>
        this.HandleWebRequestAsync<Product>(async () => Ok(await service.GetAsync(id)));

    [HttpPost]
    public Task<ActionResult<Product>> Create(Product input) =>
        this.HandleWebRequestAsync<Product>(async () => Ok(await service.CreateAsync(input)));

    [HttpDelete("{id}")]
    public Task<ActionResult<bool>> Delete(string id) =>
        this.HandleWebRequestAsync<bool>(async () =>
        {
            await service.DeleteAsync(id);
            return Ok(true); // not NoContent(): BlazorToolkit clients need a JSON body
        });
}
```

- The `this.` prefix is required: `HandleWebRequestAsync` is an extension method. Pass an `IScopeLog` as its second argument to log errors.
- Put `[FromQuery]` on `[QueryModel]` parameters. Without it ASP.NET infers a body parameter, and an action that also takes a body DTO fails at startup.
- Keep `[ApiController]`. Without it, invalid query values only end up in `ModelState` and the action still runs.

### Errors

Namespace `DevInstance.WebServiceToolkit.Exceptions`:

| Throw | Status | `errorType` |
|-------|--------|-------------|
| `BadRequestException(message, propertyName)` | 400 | 3 Validation |
| `UnauthorizedException()` | 401 | 2 General |
| `ForbiddenException()` | 403 | 2 General |
| `RecordNotFoundException(id)` | 404 | 2 General |
| `RecordConflictException(message)` | 409 | 2 General |
| `UnprocessableEntityException(message, propertyName)` | 422 | 3 Validation |
| any other exception | 500 | 1 Exception (message hidden outside Development) |

- The body is always `{ "errorType", "message", "propertyName" }` (`WebServiceError`). `RecordNotFoundException`, `RecordConflictException` and `UnauthorizedException` add their own prefix, so pass only the id or detail: `RecordNotFoundException("42")` gives `Record not found: 42`.
- For another status, derive from `WebServiceException(statusCode, message, propertyName)`.
- Outside controllers (middleware, `IExceptionHandler`) use `ControllerUtils.ToWebServiceError(exception)`.
- `errorType` must stay numeric for BlazorToolkit clients: don't add a global `JsonStringEnumConverter`.

<!-- END DevInstance.WebServiceToolkit agent instructions -->
