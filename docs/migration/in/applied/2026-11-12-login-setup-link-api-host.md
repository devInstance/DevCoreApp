---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - Client.Desktop.Core.UI.Pages.Account.Login
status: applied
related:
  - Tentrie #1298 (feature/1298-tentrie-redesign)
---

# Login page: point the "Set up the owner account" link at the Api host

## Delivery & audit log — DevCoreApp

| Date | Event |
|---|---|
| 2026-12-02 | Delivered from Tentrie `out/`. |
| 2026-12-02 | Applied in DevCoreApp as written (`Client.Desktop/Core/UI/Pages/Account/Login.razor`). Builds; the standalone-dev-server click-through was not run. |

## Why

On an empty database the Desktop login page shows "No accounts exist yet. Set up the owner
account". The link is a plain `href="/setup"`, which only works when the Api host serves the
client. When Desktop runs on its own dev server (`dotnet run` on the client project, or the
"Api + Desktop" launch profiles in `*.slnLaunch`), the browser loads `/setup` from the dev
server's origin (`http://localhost:5280`). The dev server has no `/setup`, falls back to
`index.html`, and the Blazor router shows its own "Page not found". So you can't set up the
first owner from the standard dev setup.

The page already knows setup is required, because `IAccountService.IsSetupRequiredAsync` goes to
the right Api through `ApiBaseAddress`. Only the link uses the wrong origin. This is template
behavior, so every fork has it.

## Current state

| Surface | Pattern | Consequence |
| --- | --- | --- |
| `Client.Desktop.Core.UI.Pages.Account.Login` | `<a href="/setup" target="_top">` | Relative to the client's origin; 404 page on a standalone dev server |
| `Client.Services.Core.Api.ApiBaseAddress` | `Resolve(configuration, appBaseAddress)` picks `DevServers` entry → `ApiBaseUrl` → own origin | Already the right origin for `/api`; just not used for the link |

`Client.Mobile` has no setup link, so nothing changes there.

## Proposed change

Build the link from the same API base address the client calls. In `Login.razor`:

```razor
@inject Microsoft.Extensions.Configuration.IConfiguration Configuration
...
@* /setup is a server page, not a client route: target="_top" makes the browser load it,
   from the Api host (a standalone dev server would answer with its own 404). *@
<div class="alert alert-info" role="alert">
    No accounts exist yet. <a href="@SetupUrl" target="_top" class="alert-link">Set up the owner account</a> first.
</div>
...
@code {
    private string SetupUrl => new Uri(
        {Root}.Client.Services.Core.Api.ApiBaseAddress.Resolve(Configuration, Navigation.BaseUri),
        "setup").ToString();
}
```

`{Root}` is the fork's root namespace (`DevInstance.DevCoreApp`, `DevInstance.Tentrie`, …).
WASM registers `IConfiguration` (`builder.Configuration`), so nothing new needs registering.

Results:
- Hosted by the Api: `ApiBaseAddress` returns the page's own origin, so the link stays `/setup`
  on the same host.
- Standalone dev server: the link becomes the matching `DevServers` entry's `ApiBaseUrl` +
  `/setup`, e.g. `http://localhost:5280` → `http://tentrie.dev.localhost:5211/setup`.

## Affected shared surface

- `Client.Desktop.Core.UI.Pages.Account.Login` (only this file). Tentrie has no
  `project-specific` fence in it.

## Verification

1. `dotnet build` the Desktop project.
2. Point the Api at an empty database. Run the "Api + Desktop" launch profile, or the Api plus
   `dotnet run` on Desktop. Open the login page on the dev server's origin and click
   "Set up the owner account": the Api host's `/setup` form should open.
3. Open the login page from the Api host itself (its own origin) and click the link: it should
   still open the same host's `/setup`.
