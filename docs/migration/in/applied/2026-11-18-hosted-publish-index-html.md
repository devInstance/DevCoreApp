---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - Client.Desktop (Tentrie.Client.Desktop.csproj, wwwroot/index.html)
  - Client.Mobile (Tentrie.Client.Mobile.csproj, wwwroot/index.html)
status: applied
related:
  - Tentrie #1316 Containers and backups (feature/1315-linux-support)
---

# Fix `dotnet publish` of the Api host: turn off index.html asset placeholders in both clients

## Delivery & audit log — DevCoreApp

| Date | Event |
|---|---|
| 2026-12-02 | Delivered from Tentrie `out/`. |
| 2026-12-02 | Applied in DevCoreApp: both client csproj files set `OverrideHtmlAssetPlaceholders` to false; preload, importmap and the fingerprint placeholder removed from both `index.html`. `dotnet publish src/Server/Api -c Release` succeeds; base hrefs are `/` and `/mobile/`; the published app (Production) serves `/`, `/mobile/` and both `_framework/blazor.webassembly.js` with 200. No deviations. |

## Why

`dotnet publish src/Server/Api` **fails** with:

```
error NETSDK1152: Found multiple publish output files with the same relative path:
  …\Client.Desktop\wwwroot\index.html, …\Client.Mobile\wwwroot\index.html
```

Tentrie reproduced this on SDK 10.0.403 and 11.0 RC, with and without `-r`. `dotnet build` and
`dotnet run` are fine, so it shows up only when packaging for a server or container.
Suppressing the check with `ErrorOnDuplicatePublishOutputFiles=false` makes it worse: Mobile's
`index.html` (`<base href="/mobile/">`) lands at the site root, and the placeholders are left
unfilled (`blazor.webassembly#[.{fingerprint}].js`). The site would not load.

The cause is `<OverrideHtmlAssetPlaceholders>true</OverrideHtmlAssetPlaceholders>` in both
clients. The SDK removes `index.html` from the static web assets and fills in its placeholders
(`#[.{fingerprint}]`, `<script type="importmap">`, `<link rel="preload" id="webassembly">`).
For publish, it does that only in the client's **own** publish pipeline. When the server
publishes the clients as referenced projects, that step never runs. The raw `index.html` files
then flow as plain content, without each client's `StaticWebAssetBasePath`, and collide.

## Proposed change

In both client csproj files, replace `<OverrideHtmlAssetPlaceholders>true</…>` with:

```xml
<!-- No index.html asset placeholders (#[.{fingerprint}], importmap, preload): the SDK fills them in
     only when this project is published on its own. Published through the hosting server they
     ship unfilled and both clients' index.html collide at the root (NETSDK1152). -->
<OverrideHtmlAssetPlaceholders>false</OverrideHtmlAssetPlaceholders>
```

In both `wwwroot/index.html` files:

- remove `<link rel="preload" id="webassembly" />`
- remove `<script type="importmap"></script>`
- `_framework/blazor.webassembly#[.{fingerprint}].js` → `_framework/blazor.webassembly.js`

With the feature off, `index.html` is an ordinary static web asset again and is published under
each client's base path (`wwwroot/index.html`, `wwwroot/mobile/index.html`). Nothing is lost:
the template imports no JS modules, so the import map was empty, and `MapStaticAssets` serves
the unfingerprinted `blazor.webassembly.js` with an ETag, so browsers revalidate it. The
`_framework` assemblies keep their fingerprints through the boot config.

## Verification

```bash
dotnet publish src/Server/Api -c Release -o /tmp/pub            # succeeds
grep '<base href' /tmp/pub/wwwroot/index.html                   # "/"
grep '<base href' /tmp/pub/wwwroot/mobile/index.html            # "/mobile/"
cd /tmp/pub && ASPNETCORE_ENVIRONMENT=Production dotnet <Api>.dll
```

Open `/` and `/mobile/`. Each should reach its sign-in page with no console errors. Tentrie
checked exactly this.

If the build then fails with odd Razor errors (RZ1021, RZ1009) in files you didn't touch, a
compiler server from another SDK is still running: `dotnet build-server shutdown`.
