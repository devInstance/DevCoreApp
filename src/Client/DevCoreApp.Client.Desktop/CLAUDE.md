# CLAUDE.md — Desktop client (Blazor WebAssembly admin UI)

The admin UI. Runs entirely in the browser and talks to the server only through `/api` (JWT).
Plan and rationale: [`docs/WasmMigrationPlan.md`](../../../docs/WasmMigrationPlan.md). Root
conventions (Core/App split, naming) are in the root [`CLAUDE.md`](../../../CLAUDE.md).

## Run

```bash
# Normal: run the Api host; it serves this app at "/" (same origin, no configuration)
dotnet run --project src/Server/Api/DevCoreApp.Server.Api.csproj

# Standalone dev server against a running Api host (wwwroot/appsettings.Development.json
# DevServers maps this dev server's origin to the Api host; see ApiBaseAddress)
dotnet run --project src/Client/DevCoreApp.Client.Desktop/DevCoreApp.Client.Desktop.csproj   # http://localhost:5280

# No server at all: in-memory mocks (mocks/Client/Client.Services.Mocks); sign in with anything
dotnet run -c ServiceMocks --project src/Client/DevCoreApp.Client.Desktop/DevCoreApp.Client.Desktop.csproj
```

## Pages → client services → /api

- Pages never touch HTTP. They inject a **client service interface** from
  `Client.Services/Core/<Feature>` and call it through `IServiceExecutionHost`
  (`Host.ServiceReadAsync` / `Host.ServiceSubmitAsync`), exactly as the server pages did.
- Client service interfaces mirror the server service interfaces (same names and signatures), so
  a page ports by changing `using`s. Where the server method was synchronous, the client one is
  `…Async` (it is an HTTP call).
- A client service derives from `ApiServiceBase`: `CallAsync(() => Api<T>("api/...").Get()...)`
  turns the response or the server's `ServiceActionError` into a `ServiceActionResult<T>`. Query
  models go through `.Query(model)` (encoded for you), never raw `Parameter(...)` strings.
- Binary endpoints (files, pictures) use the named `HttpClient` (`ApiClient.HttpClientName`)
  directly — the bearer token is still attached by `AuthTokenHandler`.
- Every client service needs a `[BlazorServiceMock]` twin in `mocks/Client/Client.Services.Mocks`.

## Calling services from a page

`Host.ServiceReadAsync` / `ServiceSubmitAsync` call the success handler **only when the call
worked**; on failure they set `Host.IsError` / `ErrorMessage` (the page's error banner shows it)
and skip the handler. So:

- **Everything that should happen on success goes in the handler.** Don't capture the result
  in a local and check `Host.IsError` or `result == null` after the call. That check is dead
  code.

  ```csharp
  // Wrong
  ImportCommitResult? result = null;
  await Host.ServiceReadAsync(async () => await Imports.CommitAsync(preview!.Id), r => result = r);
  if (Host.IsError || result == null)
      return;
  preview = result;
  step = 4;

  // Right
  private Task CommitAsync() => Host.ServiceReadAsync(async () => await Imports.CommitAsync(preview!.Id), r =>
  {
      preview = r;
      step = 4;
  });
  ```

  Success work that has to `await` (reload, `EventCallback.InvokeAsync`) goes in
  `sucessAsync:` (the toolkit spells it that way). It runs after `success`:
  `Host.ServiceReadAsync(call, r => preview = r, sucessAsync: _ => OnApplied.InvokeAsync())`.
  A helper that wraps a call (`RunAsync(action)`) takes an `Action done` for the caller's success
  step. It doesn't return a `bool` for the caller to test.
- **Several calls in one operation go in one chain**, never back-to-back
  `ServiceReadAsync` calls:

  ```csharp
  await Host.BeginServiceCall()
      .DispatchCall(async () => await Vendors.GetListAsync(false), r => vendors = r)
      .DispatchCall(async () => await Clients.GetProjectsAsync(false), r => projects = r)
      .ExecuteAsync();
  ```

  The calls run in order, and each success handler runs before the next call starts. A later
  call may use what an earlier handler set, for example a record and then the list it belongs to. The first failure stops the chain and shows its error.
  `ExecuteAsync()` returns `true` only if every call worked. Test that result when something
  must follow the whole chain, such as opening a dialog once its lists have loaded. A save
  followed by a reload is a chain too: the reload runs only if the save worked.
- `Host.IsError` belongs in markup: `@if (!Host.IsError) { <LoadingState /> }` chooses
  between the spinner and the error banner. In code it is only for an error-path action (e.g.
  reload after a 409 to show the conflict banner). Never use it as a success guard.

## Texts

Pages that every user sees (account, profile, home, errors) take their texts from `IStringLocalizer<Texts>` and use
`<LocalizedValidator />`. Administration pages are English only. See [`docs/Localization.md`](../../../docs/Localization.md).

## Dates and times

Everything from the API is **UTC**. Never `ToString()` an API `DateTime` in a page:

- markup: `<LocalTime Value="item.CreateDate" Format="g" />` or `@LocalClock.Format(item.CreateDate, "g")`
- grid columns / code: `LocalClock.Format(value, "g", "-")`
- date inputs: pass the picked (local) value to the client service; the service converts it with
  `ILocalTimeService.ToUtc` before calling the API.

The zone is the user's profile `TimeZoneId`, falling back to the browser's.

## Authorization

- `[Authorize(Policy = PermissionDefinitions.X.Y.Z)]` on pages and `<AuthorizeView Policy="…">` in
  markup use the permissions from `api/me` — for showing/hiding only; the API enforces the same
  keys. Use the permission the page's API calls need (GET → `View`, POST → `Create`, …).
- Nested `<AuthorizeView>`s need distinct `Context` names.

## Pictures and other authenticated resources

`<img src="api/...">` sends no bearer token. Load through the service
(`IProfilePictureService.GetDataUrlFromPathAsync`) and bind the returned `data:` URL.
