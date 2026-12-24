---
origin: NoCrast
targets: [DevCoreApp]
scope:
  - Client.Services.Core.Auth.AuthTokenStore
  - Client.Services.Core.Auth.TokenRefresher
  - Client.Services.Core.Auth.AuthTokens
  - Client.Services.Core.Auth.TokenStorage
  - Client.Services.Core.Auth.AuthService
  - Server.Services.Core.Authentication.JwtAuthService
  - Shared.Model.Core.Authentication.JwtSettings
  - Shared.Model.Core.Authentication.JwtLoginRequest
status: pending
related:
  - NoCrast #1345 (Re-login behavior)
  - ThreadIQ #1335 (Stay logged in for 7 days): the same fixes, made there first without an outbound note
---

# Sessions end several times a day: server hiccups and a second tab sign the user out; optional "Stay logged in"

## Why

Users were sent to the login page "when the token expired", although the refresh token lasts days.
The cause is in the shared client auth code, so every product has it:

1. Each tab keeps its own `AuthTokenStore.Current`, loaded from `localStorage` once.
2. Tab A refreshes (every 15 minutes while in use): the server rotates the refresh token and tab A
   writes the new pair to `localStorage`.
3. Tab B, open but idle, still holds the old pair in memory. Its next request refreshes with the old
   refresh token. The server takes the reuse for theft and revokes every session of the user.

Two tabs refreshing at the same moment hit the same reuse detection.

Separately, `TokenRefresher` signs the user out whenever the refresh call doesn't succeed. That
includes IIS answering 502/503 while it recycles the app pool or starts the app after its idle
timeout, any 5xx, a timeout, and an HTML error page that isn't JSON (which throws). The refresh token is
still valid in all of these cases. When the refresh fails, `AuthTokenHandler` also sends the request with
no token at all, so the API's 401 sends the page to the login screen.

ThreadIQ (#1335) found the same problems and fixed them in its copy. DevCoreApp `master` (6dbc765,
2026-11-23) has none of the fixes.

## Current state

| Surface | Today | Consequence |
|---|---|---|
| `TokenRefresher.RefreshAsync` | uses `store.GetAsync()` (the in-memory copy) | refreshes with a token another tab rotated |
| `TokenRefresher.RefreshAsync` | any failed refresh, including 5xx and timeouts, clears the session | a server restart signs everyone out |
| `AuthTokenHandler` | sends no token when the refresh failed; returns the API's 401 | the page shows the login screen during an outage |
| `JwtAuthService.RefreshAsync` | any reuse of a revoked token revokes every token of the user | the race between two tabs signs the user out everywhere |
| Login | one refresh-token lifetime for everybody | no "Remember me" choice |

## Proposed change

Bug fix (needed):

- `AuthTokenStore.ReloadAsync()`: re-read `ITokenStorage`; null there → `ClearAsync()` (another tab signed out).
- `TokenRefresher.RefreshAsync`: start from `ReloadAsync()`. If the stored access token differs from
  the stale one and is not due, return it without refreshing. If the server refuses the refresh,
  `ReloadAsync()` again: a different refresh token there means another tab won a simultaneous
  refresh; return its access token instead of signing out.
  Before giving up, wait `RaceSettleDelay` (1.5 s) and reload once more: the winner's answer can arrive after ours.
- `TokenRefresher.RefreshAsync`: only the server's answer ends the session. A 5xx, 408 or 429, or an
  `HttpRequestException`, `TaskCanceledException`, `JsonException` or `NotSupportedException`, returns null
  and keeps the session.
- `AuthTokenHandler`: when the up-front refresh returns null, send the stored (old) token anyway. When
  the refresh after a 401 returns null and the session is still stored, return 503 instead of the 401,
  so the page shows an error rather than the login screen.
- `JwtAuthService.RefreshAsync`: a revoked token with `ReplacedByTokenHash` whose `RevokedAt` is within
  `JwtSettings.RefreshTokenReuseGraceSeconds` (60) is refused without revoking every session.
  Older reuse is still theft. (ThreadIQ keeps the same rule in `RefreshTokenPolicy.IsConcurrentRotation`.)

Feature (optional): "Stay logged in"

- `JwtLoginRequest.RememberMe`. True: refresh token lives `RefreshTokenExpirationDays`. False:
  `JwtSettings.SessionRefreshTokenExpirationHours` (24).
- A rotated token keeps its sign-in's lifetime (`ExpiresAt - CreatedAt`, capped at `RefreshTokenExpirationDays`), sliding.
- `AuthTokens.SessionOnly` (default false, so stored sessions from before read as persistent);
  `BrowserTokenStorage` keeps a session-only pair in `sessionStorage`, otherwise `localStorage`, and
  loads from either. `AuthService.LoginAsync` sets it from `!RememberMe`; `TokenRefresher` carries it over.

NoCrast's code is fenced `#region project-specific NoCrast: ... (#1345)` in each file above.

## Affected shared surface

The files in `scope`. In NoCrast, `JwtAuthService` already has fences for user-name sign-in.

## Verification

- `TokenRefresherTests` (NoCrast `tests/Client/Client.Desktop.Tests/App/Services/Auth`): another tab's
  tokens are used, a due stored pair is refreshed with the stored refresh token, a lost race keeps
  the session, a 502/503/500 keeps the session, a rejected refresh signs out.
- `AuthTokenHandlerTests`: a 401 whose refresh fails on the server's side becomes a 503 and keeps the
  session; a rejected refresh stays a 401 and signs out.
- `JwtAuthServiceTests.RefreshReusedRightAfterRotationTest` and `RefreshTokenLifetimeTest`;
  `RefreshRotatesAndDetectsReuseTest` backdates the rotation past the grace.
- Manual: two tabs signed in; use one for over 15 minutes, then act in the other: it stays signed in.
- Manual: stop the API (or recycle the IIS app pool) and wait out the access token; the next action shows
  an error rather than the login screen, and works again once the API is back.
