---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - Server.Api.Core.Hosting.ReverseProxyHosting
  - Server.Api.Program
  - Server.Api.appsettings
status: applied
related:
  - Tentrie #1315 Linux Support (feature/1315-linux-support)
  - docs/DeploymentPlan.md
---

# Honour X-Forwarded-For / X-Forwarded-Proto from a trusted reverse proxy

## Delivery & audit log — DevCoreApp

| Date | Event |
|---|---|
| 2026-12-02 | Delivered from Tentrie `out/`. |
| 2026-12-02 | Applied in DevCoreApp: new `Server.Api.Core.Hosting.ReverseProxyHosting`, registered next to `AddWasmClientCors`, `UseReverseProxySupport()` first after `builder.Build()`, `ReverseProxy` section in `appsettings.json`. Build and tests green. The audit-row IP check (X-Forwarded-For through a request that writes audit data) was **not** run; it needs a signed-in session. |

## Why

Any Linux or container deployment puts a TLS-terminating proxy (Caddy, nginx, a cloud load
balancer) in front of Kestrel, and the proxy talks to the app over plain http. The template never
calls `UseForwardedHeaders()`, so behind a proxy the app sees every request as `http` from the
proxy's IP:

- `UseHttpsRedirection()` redirects requests that already came in over https, which can loop.
- `Request.Scheme` is wrong, so any absolute link built from the request (account emails when
  `App:BaseUrl` is empty) is `http://`.
- `IOperationContext.IpAddress`, audit logs and login history record the proxy's address.

Every fork deploys behind a proxy, so this belongs in `Core`.

## Current state

| Surface | Pattern | Consequence |
| --- | --- | --- |
| `Server.Api.Program` | No `UseForwardedHeaders` | Scheme and client IP come from the proxy hop |
| `Server.Api.appsettings` | No proxy settings | Nothing to configure which proxies are trusted |

## Proposed change

1. New `Server.Api.Core.Hosting.ReverseProxyHosting` (static class):
    - `AddReverseProxySupport(IServiceCollection, IConfiguration)` configures
      `ForwardedHeadersOptions`: `XForwardedFor | XForwardedProto`, `ForwardLimit = 1`, and adds
      each `ReverseProxy:KnownNetworks` entry (`System.Net.IPNetwork.Parse`) to
      `KnownIPNetworks` and each `ReverseProxy:KnownProxies` entry to `KnownProxies`. Use
      `KnownIPNetworks`: `KnownNetworks` is obsolete in .NET 10. Loopback stays trusted by default.
    - `UseReverseProxySupport(IApplicationBuilder)` → `app.UseForwardedHeaders()`.
2. `Program.cs`:
    - `builder.Services.AddReverseProxySupport(builder.Configuration);` next to `AddWasmClientCors`.
    - `app.UseReverseProxySupport();` as the **first** middleware after `builder.Build()`, before
      the exception handler, HSTS, HTTPS redirection and `UseCorrelationId`.
3. `appsettings.json`:

```jsonc
"ReverseProxy": {
  // Proxies allowed to set X-Forwarded-For/-Proto (loopback is always trusted).
  // Behind Docker Compose: the compose network, e.g. [ "172.16.0.0/12" ].
  "KnownNetworks": [],
  "KnownProxies": []
},
```

With nothing configured, forwarded headers from remote callers are ignored, so direct hosting
behaves exactly as before. Headers are never trusted from arbitrary senders, because that would
let any client spoof its IP.

Don't use `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` instead: it clears the known-network list
and trusts every sender.

## Affected shared surface

- `Server.Api.Core.Hosting.ReverseProxyHosting` (new)
- `Server.Api.Program`: two lines. A fork with fenced middleware ordering must keep
  `UseReverseProxySupport()` first.
- `Server.Api.appsettings`: the new `ReverseProxy` section

## Verification

- `dotnet build`.
- Run with `ReverseProxy:KnownNetworks = ["127.0.0.0/8"]` and send
  `curl -H "X-Forwarded-Proto: https" -H "X-Forwarded-For: 203.0.113.7" http://localhost:<port>/api/...`
  to a request that writes an audit row. The row should record `203.0.113.7`.
- Without the setting, the same request from another machine should record that machine's IP.
