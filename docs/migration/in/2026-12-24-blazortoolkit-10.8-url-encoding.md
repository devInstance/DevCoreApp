---
origin: BlazorToolkit / WebServiceToolkit (library upgrade)
targets: [DevCoreApp, Tentrie, ThreadIQ, nocrast]
scope:
  - Client.Services.Core.Api.ApiQueryExtensions
  - Client.Services.Core.GridProfiles.GridProfileService
  - Client.Services.Core.Organizations.OrganizationService
  - Client.Services.Tests.Core.ApiQueryExtensionsTests
  - package versions in every csproj
status: pending   # pending | applied
related:
  - https://github.com/devInstance/BlazorToolkit/blob/master/docs/upgrading-to-10.8.md
---

# BlazorToolkit 10.8.0: the library URL-encodes, so our code must stop doing it

This doc was delivered to every target directly. DevCoreApp does not need to fan it out.

**Do not start until the packages in step 1 are on nuget.org.** Apply all steps in one commit: with only the
package upgraded, everything still compiles, but searches, dates and filters are encoded twice
(`a&b` arrives as `a%26b`).

## Why

BlazorToolkit wrote path segments and query values into URLs unencoded, so `ApiQueryExtensions` and `Segment()`
encoded them first. From 10.8.0 the library encodes them itself.

## Current state

| Surface | Today | With 10.8.0 and no change here |
|---|---|---|
| `ApiQueryExtensions.Format` (used by `Query` and by direct `.Parameter(name, ApiQueryExtensions.Format(x))` calls) | encodes | encoded twice |
| `.Parameter("...", Segment(x))` in `GridProfileService` and `OrganizationService` | encodes | encoded twice |
| `Api<T>($"api/x/{Segment(id)}/...")` and other URL strings | encodes | still correct: the library does not encode the URL passed to `Create` |

Per repo:

| Repo | Steps that apply |
|---|---|
| DevCoreApp | all |
| Tentrie | all. Keep the fenced `DateOnly` case in `ApiQueryExtensions`; it does not encode |
| ThreadIQ | all. The ~50 `.Parameter(..., ApiQueryExtensions.Format(...))` calls under `App/` need **no** edit: step 2 fixes them |
| nocrast | 1, 2, 5. It has no `Segment()` inside `.Parameter()` and no `ApiQueryExtensionsTests`. It comes from 10.5.2, so it also needs the extra package in step 1 |

## Proposed change

1. **Packages**, in every csproj that references them:

   | Package | Version |
   |---|---|
   | `DevInstance.BlazorToolkit`, `DevInstance.BlazorToolkit.Components` | 10.8.0 |
   | `DevInstance.WebServiceToolkit.Common` | 10.4.1 |
   | `DevInstance.WebServiceToolkit` | 10.3.4 |
   | `Microsoft.AspNetCore.*`, `Microsoft.Extensions.*`, `Microsoft.EntityFrameworkCore*` | at least 10.0.16, all the same version |
   | `DevInstance.LogScope*` | at least 10.1.1 |

   BlazorToolkit needs the last two; with older versions restore fails with `NU1605` or `NU1107`.

   **nocrast only:** also add `DevInstance.BlazorToolkit.Components` 10.8.0 to `NoCrast.Client.Desktop.csproj`. The app
   uses `ErrorMessageBanner`, `PageProgress`, `DataPager`, `ModelDataPager` and `SortableHeader`, which moved to that
   package in 10.6.0. Without it the build only warns (`RZ10012`) and the components disappear from the pages.

2. **`ApiQueryExtensions.Format`**: remove all five `Uri.EscapeDataString(...)` calls and keep the formatting.

   ```csharp
   case string s:
       return s.Length == 0 ? null : s;
   case DateTime d:
       return ToUtc(d).ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
   // bool: unchanged
   case Enum e:
       return e.ToString();
   // IEnumerable: unchanged
   case IFormattable f:
       return f.ToString(null, CultureInfo.InvariantCulture);
   default:
       return value.ToString() ?? "";
   ```

   Update the class remarks: the helper now only *formats* (UTC dates, invariant culture, camel-case names, nulls left
   out). Do not replace it with the library's `Query`, which formats dates and names differently.

3. **`Segment()` inside `.Parameter()`**: pass the plain value.

   ```csharp
   .Parameter("profileName", profileName)        // GridProfileService.GetAsync
   .Parameter("parentId", parentPublicId)        // OrganizationService, list
   .Parameter("parentId", newParentPublicId)     // OrganizationService, move
   ```

   **Keep** `Segment()` and `Uri.EscapeDataString` wherever they build a URL string: `Api<T>($"...")`,
   `Http.GetAsync($"...")`, `NavigateTo($"...")`.

4. **`ApiQueryExtensionsTests`**: commas are now encoded too (the server decodes them before binding), so change
   `"sortBy=-CreateDate,Name"` to `"sortBy=-CreateDate%2CName"`. The other assertions stay; they now prove that
   values are encoded exactly once.

5. **Look for call sites added since this doc was written.** Every hit must be in a URL string, not in `.Parameter()`,
   `.Path()`, or the id of `.Get()`/`.Put()`/`.Delete()`:

   ```bash
   git grep -nE "Segment\(|EscapeDataString" -- "src/Client/*.cs" "mocks/*.cs"
   ```

6. **Agent instructions**: if `CLAUDE.md` contains the `BEGIN DevInstance.BlazorToolkit` / `BEGIN DevInstance.WebServiceToolkit`
   blocks, replace both with the current ones from the library repos. In DevCoreApp's "Toolkit Library Reference"
   table, also delete the row about `Uri.EscapeDataString`, because the block no longer says that.

## Other behavior changes in these versions

- A successful response without a body (204) now gives `default` instead of an error.
- `ModelListResult.CreateList` (and so `PagedList.Create`) returns `Page = 0` for an empty result; it was `-1`.
- `ModelListResult.SingleItemList` returns `Page = 0`; it was `1`.
- `[DefaultValue(10)]` on a `decimal`, `long` or enum query property is converted instead of causing a 500.

## Affected shared surface

`Client.Services.Core.Api.ApiQueryExtensions` (Tentrie has a fence in `Format`),
`Client.Services.Core.GridProfiles.GridProfileService`, `Client.Services.Core.Organizations.OrganizationService`,
`Client.Services.Tests.Core.ApiQueryExtensionsTests`.

## Verification

1. Build the solution, then run the `Client.Services.Tests` project where there is one.
2. Run the app, search a list for `a&b #1/2+3%`, and look at the request in the browser's network tab. It must contain
   `search=a%26b%20%231%2F2%2B3%25`. If you see `%2526`, a value is still encoded twice.
3. Filter a list by date (for example the email log) and check that it returns rows.
