# CLAUDE.md — Project Conventions

## Architecture: API host → Services → Repository

This project is the **server**: the `/api` controllers, the SignalR hub, health checks, background
jobs, and the host for the two WASM clients (Desktop at `/`, Mobile at `/mobile`, via project
references — see `Core/Hosting/WasmClientHosting.cs`). It renders exactly two pages itself, as Razor
Pages under `Core/Pages`: the first-run owner `/setup` and `/Error`. All UI lives in
`src/Client/*` — see [`../../Client/DevCoreApp.Client.Desktop/CLAUDE.md`](../../Client/DevCoreApp.Client.Desktop/CLAUDE.md).

```
WASM client → /api controller (ApiControllerBase) → Service → Repository
```

### Service Pattern
- Define an interface (`I{Entity}Service`) for each service
- Inherit from `BaseService`
- Annotate with `[BlazorService]`
- Return `ServiceActionResult<T>` (use `ServiceActionResult<T>.OK(data)`)
- Open **one unit of work per public method** — `await using var repo = RepositoryFactory.Create();`
  — then access data via `repo.GetXxxQuery(AuthorizationContext.CurrentProfile)`. There is no
  shared scoped `Repository` property on `BaseService` any more (it was removed when concurrent
  Blazor Server components collided on a shared context; concurrent API requests need the same
  isolation). Private helpers that touch data
  take an `IQueryRepository repo` parameter instead of creating their own.
  See [`../Database/UnitOfWork.md`](../Database/UnitOfWork.md).
- Create new records via `query.CreateNew()` + `entity.ToRecord(dto)` + `query.AddAsync(record)`
- Update existing records via `entity.ToRecord(dto)` + `query.UpdateAsync(record)`
- Background work (e.g., email) via `IBackgroundWorker.Submit()`
- DI registration is automatic — `[BlazorService]` + `AddBlazorServices()` registers the class under each of its interfaces, or under its concrete type only when it implements none. Inject services by interface.

### Logging
- Create a local logger in the constructor: `log = logManager.CreateLogger(this);`
- Start each method with a trace scope: `using var l = log.TraceScope();`
- Use shorthand methods on the scope: `l.I("info message")`, `l.E("error message")`
- Do **not** use `ILogger` / `LogInformation` / `LogError` — use `IScopeLog` from `DevInstance.LogScope`

### ID Generation
- Use `IdGenerator.New()` from `DevInstance.WebServiceToolkit.Common.Tools` for generating unique public IDs and temporary values (e.g., temp passwords)

### DTOs
- DTOs (`{Entity}Item`, request types) carry validation attributes (`[Required]`, `[EmailAddress]`,
  …) directly. `[ApiController]` enforces them and answers a `WebServiceError` 400 naming the field;
  the WASM forms use the same attributes client-side.

### Naming Conventions
- **DTO / View Model:** `{Entity}Item` (e.g., `UserProfileItem`)
- **Service Interface:** `I{Entity}Service` (e.g., `IUserProfileService`)
- **Service Implementation:** `{Entity}Service` (e.g., `UserProfileService`)
- **Service Mock:** `{Entity}ServiceMock` (e.g., `UserProfileServiceMock`)
- **Decorators:** `{Entity}Decorators` — extension methods `ToView()` / `ToRecord()` for model ↔ DTO conversion
  - `ToView()` converts database model → DTO
  - `ToRecord()` maps DTO fields onto an existing database entity
- **Database Model:** `{Entity}` inheriting `DatabaseObject`

### Background Email
Queue emails via `IBackgroundWorker.Submit()` with a `BackgroundRequestItem` of type `SendEmail` containing an `EmailRequest`.

### Email Templates
- HTML templates live in `wwwroot/email-templates/`
- Template names are string constants in `EmailTemplateName`
- Template metadata (subject, path, isHtml) is registered in `EmailTemplateRepository`
- Render templates via `IEmailTemplateService.RenderAsync(name, placeholders)` — returns `EmailTemplateResult` with `Subject`, `Content`, `IsHtml`
- Placeholders use `{{Key}}` syntax in both subject and body
- To add a new template: add a constant to `EmailTemplateName`, register in `EmailTemplateRepository`, create the HTML file in `wwwroot/email-templates/`

### API Controller Pattern
- Routes are literal `[Route("api/...")]`; controllers derive from `Core/Controllers/ApiControllerBase`
  (which carries `[ApiController]`) and put the page's permission policy on the class or action.
- Each action makes **one** service call: `return HandleServiceAsync(() => _service.DoAsync(...));`
  Success returns the bare result (no `ServiceActionResult` envelope); failures and thrown
  WebServiceToolkit exceptions become a `WebServiceError` body the Blazor clients read as
  `ServiceActionError`.
- No mapping, validation or branching in controllers. When something must happen there (reading
  an `IFormFile` stream, client IP), say why in a comment.
- Every `DateTime` on the wire is UTC (`UtcDateTimeJsonConverter`); clients convert for display.
- Full wire contract: [`docs/Api.md`](../../../docs/Api.md). Walk-through of a feature across all
  layers: [`CONTRIBUTING.md`](CONTRIBUTING.md). Plan and rationale:
  [`docs/WasmMigrationPlan.md`](../../../docs/WasmMigrationPlan.md).

### Import/Export Engine
Generic CSV/Excel import and export for any entity type via handler pattern. Full documentation: [`../Services/Core/ImportExport/ImportExport.md`](../Services/Core/ImportExport/ImportExport.md).

### MCP Server (`Core/Mcp`)
User-facing setup (enabling, tokens, connecting clients): [`docs/Mcp.md`](../../../docs/Mcp.md).
An MCP (Model Context Protocol) endpoint for AI clients, hosted in this app over Streamable HTTP
(official `ModelContextProtocol.AspNetCore` SDK). **Off by default** — `Mcp:Enabled`, `Mcp:Path`
(default `/mcp`, never under `/api`), `Mcp:SessionMode` (default `Stateless`). Core contributes only
`whoami`.
- **Adding tools:** an `[McpServerToolType]` class with `[McpServerTool]` methods, registered from the
  feature's own wiring with `services.AddMcpTools<T>()` or `AddMcpToolsFromAssembly(asm)` (order vs.
  `AddCoreMcpServer` does not matter). A tool is a controller action in another shape: inject the
  **service interface** as a method parameter, make one call, unwrap with `GetResultOrThrow()`. Never
  reach the repository.
- **Put the same `[Authorize(Policy = PermissionDefinitions…)]` on the tool as on the matching
  controller action** — the endpoint only proves the caller is signed in; the policy is what hides the
  tool from `tools/list` and refuses the call.
- `McpToolInvocationFilter` logs each call once (user, organization, tool, outcome, duration; never
  arguments or results) and maps exceptions like `/api` does; 5xx becomes a fixed message plus the
  correlation id. Two hooks because the SDK refuses unauthorized/unknown-tool calls before any
  call-tool filter runs.
- **Authentication: bearer tokens only, MCP only.** The endpoint authenticates through the `Mcp` policy
  scheme, which forwards to the first `IMcpBearerTokenScheme` that claims the token. Personal access
  tokens (`pat_…`, `Core/Mcp/Authentication`) are the first, OAuth access tokens (`oat_…`) the second.
  The host's login JWT and `X-Api-Key` do not open `/mcp`, and neither token opens `/api`.
- **OAuth for connectors (`Core/OAuth` + `Services/Core/OAuth`, off unless `Mcp:OAuth:Enabled`)** —
  Claude.ai / Claude Desktop custom connectors sign in by URL alone. A hand-rolled authorization server:
  opaque `oat_`/`ort_` tokens stored as SHA-256 hashes (no JWT, no OpenIddict), open dynamic client
  registration, PKCE S256 only, refresh rotation with reuse detection, and an **organization picker on
  the Desktop consent page** (`/oauth/consent`) that binds the grant exactly as a PAT is bound. The
  protocol endpoints are minimal APIs mapped by `MapCoreMcpServer` (not controllers: OAuth error
  bodies are `{error, error_description}`, forms are read with `ReadFormAsync` so `UseAntiforgery`
  leaves them alone), rate-limited per address by an endpoint filter. `Mcp:OAuth:Issuer` is required and
  never derived from the request. While on, the OAuth scheme is also the endpoint's **challenge scheme**,
  so every `401` carries `resource_metadata=…`. Grants are "connected apps" on `/user/access-tokens` and
  `/admin/access-tokens` (`api/me/oauth-grants`, `api/oauth-grants`). Expired rows and abandoned clients
  are removed daily by `OAuthMaintenanceHostedService`.
- **Personal access tokens** (`PersonalAccessTokens` table, `Services/Core/AccessTokens`): one user, one
  organization (stamped at creation), SHA-256 hash only, plaintext returned once. A token is refused
  once revoked or expired, when its owner is locked out, **or when the owner can no longer see its
  organization**. Its organization is the request's whole scope via the `BoundOrganization` claim
  (`PermissionClaimsTransformation`): primary, and the visible set narrowed to it and its sub-organizations
  the owner can see — never another organization the owner also belongs to (`McpIntegrationTests`). A binding the owner can no longer see yields no permissions and no organizations,
  never a fallback to the owner's own context. Permissions are the owner's own. Users manage theirs at
  `/user/access-tokens` (`api/me/access-tokens`, no permission); `Admin.AccessTokens.Manage` lists and
  revokes everyone's in the admin's organizations (`/admin/access-tokens`). `LastUsedAt` is written by
  `ExecuteUpdate` at most once a minute, deliberately outside the audit trail, and the table has no
  database audit trigger (it would copy the hash into `AuditLogs`).

### Roles
Defined in `ApplicationRoles`: Owner, Admin, Manager, Employee, Client. Owner is the super-admin role and is typically excluded from user-assignable roles.

## Service Mocks

Server mocks let the **API** run without a real database or external dependencies: the controllers
return fake data generated with [Bogus](https://github.com/bchavez/Bogus). For UI work with no
server at all, use the **client** mocks instead (`mocks/Client/Client.Services.Mocks`, Desktop
`-c ServiceMocks`) — same data generators, retargeted to the client service interfaces. A new
service normally needs both.

### Build Configuration
The solution has a `ServiceMocks` build configuration. Use it to run with mock services:
- **Visual Studio**: Select `ServiceMocks` from the configuration dropdown
- **CLI**: `dotnet build -c ServiceMocks` / `dotnet run -c ServiceMocks`

The `SERVICEMOCKS` preprocessor symbol controls which services are registered in `Program.cs`:
```csharp
#if !SERVICEMOCKS
    builder.Services.AddBlazorServices();                                   // registers [BlazorService] classes
    builder.Services.AddBlazorServices(typeof(UserProfileService).Assembly);
#else
    builder.Services.AddBlazorServicesMocks();                                      // registers [BlazorServiceMock] classes
    builder.Services.AddBlazorServicesMocks(typeof(UserProfileServiceMock).Assembly); // from mocks assembly
    builder.Services.AddBlazorServicesMocks(typeof(UserProfileService).Assembly);    // dual-annotated services from real assembly
#endif
```

### Project Structure
```
mocks/Server/Services.Mocks/
├── DevCoreApp.Server.Services.Mocks.csproj   # References real services project + Bogus
└── Core/                                    # mirrors Server.Services/Core/<Feature>
    ├── UserAdmin/
    │   └── UserProfileServiceMock.cs        # Mock for IUserProfileService
    └── Email/
        └── EmailLogServiceMock.cs           # Mock for IEmailLogService
```

### Creating a New Mock
1. Create `{Entity}ServiceMock.cs` in `mocks/Server/Services.Mocks/Core/<Feature>/`
2. Implement the service interface (e.g., `IUserProfileService`)
3. Annotate with `[BlazorServiceMock]` (not `[BlazorService]`)
4. Generate fake data in the constructor using Bogus `Faker<T>`
5. Store data in an in-memory `List<T>` and operate on it
6. Add `await Task.Delay(delay)` in async methods to simulate latency

```csharp
[BlazorServiceMock]
public class UserProfileServiceMock : IUserProfileService
{
    const int TotalCount = 100;
    List<UserProfileItem> modelList;
    private int delay = 500;

    public UserProfileServiceMock()
    {
        var faker = new Faker<UserProfileItem>()
            .RuleFor(u => u.Id, f => IdGenerator.New())
            .RuleFor(u => u.Email, f => f.Internet.Email())
            .RuleFor(u => u.FirstName, f => f.Name.FirstName())
            .RuleFor(u => u.LastName, f => f.Name.LastName());
        modelList = faker.Generate(TotalCount);
    }

    // Implement interface methods operating on modelList...
}
```

### Dual-Annotated Services
Services that have no mock and should work in both modes (e.g., `GridProfileService`, `AccountService`) must carry **both** attributes:
```csharp
[BlazorService]
[BlazorServiceMock]
public class GridProfileService : BaseService { ... }
```
This ensures they are registered by both `AddBlazorServices()` and `AddBlazorServicesMocks()`.
