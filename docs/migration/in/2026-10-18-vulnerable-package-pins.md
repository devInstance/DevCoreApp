---
origin: NoCrast
targets: [DevCoreApp]
scope:
  - "*.csproj"   # package versions in Server.Api, Client.*, Email.MailKit
status: pending
related:
  - NoCrast #1260 (docs/Net10MigrationPlan.md, Phase 1)
---

# Bump package pins that restore with known vulnerabilities

## Why

While moving NoCrast to the DevCoreApp package set, `dotnet restore` reported advisories against the versions DevCoreApp pins. Package versions are shared surface, since every fork copies them from the template.

## Current state

| Package (DevCoreApp pin) | Advisory | Pulled by |
|---|---|---|
| `Microsoft.AspNetCore.Components.WebAssembly.Server` 10.0.12 | NU1903 high: GHSA-g27p-qf6j-c96c, GHSA-qjpx-jqm5-h2c4 | Server.Api |
| `MimeKit` 4.15.0 | NU1902 moderate: GHSA-g7hc-96xr-gvvx | `MailKit` 4.15.0 (Email.MailKit) |
| `System.Security.Cryptography.Pkcs` 10.0.0 | NU1903 high: GHSA-846f-f764-76mx; NU1902 moderate: GHSA-2fmv-rv2c-59x7 | `MimeKit` (transitive, still 10.0.0 with MailKit 4.18.1) |

## Proposed change

- All `Microsoft.*` 10.0.12 references → **10.0.13**: AspNetCore, EF Core, Extensions, Identity.
- `MailKit` 4.15.0 → **4.18.1**.
- Add a direct `System.Security.Cryptography.Pkcs` **10.0.13** reference to the MailKit email provider project, with a comment explaining it overrides MimeKit's transitive 10.0.0.

## Affected shared surface

Every `.csproj` that references `Microsoft.*` 10.0.12, plus `Email/MailKit/*.csproj`.

## Verification

- `dotnet restore DevInstance.DevCoreApp.slnx` reports no NU1902/NU1903 warnings.
- `dotnet build` (Debug, Release, ServiceMocks) and `dotnet test` stay green.
- Send a password-reset email through MailKit to confirm the provider still works.
