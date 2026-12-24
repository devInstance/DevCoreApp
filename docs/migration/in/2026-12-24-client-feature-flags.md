---
origin: ThreadIQ
targets: [DevCoreApp]
scope:
  - Shared.Model.Core.FeatureFlags.FeatureClaims                   # new
  - Shared.Model.Core.UserAdmin.CurrentUserItem                    # + Features
  - Server.Services.Core.FeatureFlags.IFeatureFlagService          # + GetEnabledFlagsAsync
  - Server.Services.Core.UserAdmin.CurrentUserService
  - Server.Api.Core.Controllers.RequireFeatureAttribute            # new
  - Client.Services.Core.Auth.ApiAuthenticationStateProvider
  - Client.Services.Core.Auth.ClientPermissionPolicyProvider       # Feature:<name> policies
status: pending
change: "ThreadIQ fa3c274"
---

# Feature flags in the WASM clients, and a server-side gate for controllers

_Written at the hub on 2026-12-24 from ThreadIQ's code. ThreadIQ never sent a document for this._

## Why

Flags are evaluated on the server only, so a client cannot hide UI that is behind a flag.

## Proposed change

1. `GET api/me` returns `Features`: the names of the flags that are on for this user.
2. The client adds one `Feature` claim per flag. `<AuthorizeView Policy="Feature:Reports">` hides UI. This
   is for display only.
3. `[RequireFeature("Reports")]` on a controller or action answers 404 when the flag is off. Anonymous
   actions are not gated.
4. `GetEnabledFlagsAsync` caches the list of names; `InvalidateCache` clears it too.

**Keep DevCoreApp's evaluation rules.** ThreadIQ's `IsEnabledAsync` does not match users by `PublicId`
and lost the check that a disabled global flag wins over its rollout percentage.

## Verification

`ApiAuthenticationStateProviderTests` covers the claims and policies. Add tests for the attribute and the list.
