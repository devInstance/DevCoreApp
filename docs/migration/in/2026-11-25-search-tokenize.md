---
origin: ThreadIQ
targets: [DevCoreApp]
scope:
  - Shared.Utils.Core.SearchTokens                       # new: Split() + Matches()
  - Server.Database.Core.Data.Queries.Core*Query          # 14 shared queries: Search() tokenized (list below)
  - Server.Services.Core.Search.SearchHighlighter         # per-word highlights + new Merge()
  - Server.Services.Core.Roles.RoleManagementService      # GetRolesAsync search: tokenized, and was case-sensitive
  - docs/Api.md                                           # canonical wire contract: `search` parameter row
status: pending
change: "<fill in the #1337 commit SHA once it is on main>"
related:
  - ThreadIQ issue #1337 "Search doesn't work properly"
  - docs/migration/out/2026-10-20-search-highlight-ranges.md (made Search() case-insensitive; this builds on it)
---

# Search matches every word of the search, not the whole string

## Delivery & audit log — DevCoreApp

| Date | Event |
|---|---|
| 2026-11-25 | Authored in ThreadIQ `out/` under `#1337`. Not yet delivered. |

## Why

Every query's `Search()` compared the **whole** search string against **one column at a time**. A
search for "Yuriy" found the user "Yuriy Frankiv", but a search for "Yuriy Frankiv" found nothing, because
no single column holds both words (`FirstName` and `LastName` are separate). The same thing broke any
search that combined fields: a user's name plus email domain, or an organization's name plus location.

The fix is to split the search into words and require **every word to match some searched column**
(AND across words, OR across columns). This is generic list behaviour, so it belongs in `Core`.

## Current state (DevCoreApp, before this change)

| Surface | Behaviour |
|---|---|
| `Core*Query.Search(string search)` | `var term = search.ToLowerInvariant();` then one `where colA.ToLower().Contains(term) \|\| …`. A multi-word search only matches when the full phrase sits in one column. |
| `SearchHighlighter` | Highlights occurrences of the full phrase, so it agrees with the old query rule. |
| `RoleManagementService.GetRolesAsync` | `r.Name!.Contains(search)`, with no lower-casing: **case-sensitive** on PostgreSQL. It was missed by the #1269 case-insensitivity pass. |

## Proposed change

### 1. `Shared.Utils.Core.SearchTokens` (new, BCL only, WASM-safe)

```csharp
public static class SearchTokens
{
    public const int MaxTokens = 6;
    // Lower-cased words, split on whitespace , ; — de-duplicated, in order, capped at MaxTokens.
    public static string[] Split(string? search);
    // In-memory twin for client-side filters: every token occurs (OrdinalIgnoreCase) in some field.
    public static bool Matches(string? search, params string?[] fields);
}
```

Copy ThreadIQ's `src/Shared/Utils/Core/SearchTokens.cs` verbatim, changing only the namespace prefix.

### 2. Every `Core*Query.Search()`

Replace `var term = search.ToLowerInvariant();` plus the single `from … where … select` with one `Where`
per word. The predicate body is unchanged:

```csharp
public IUserProfilesQuery Search(string search)
{
    // Every word must match some column (AND across words, OR across columns), so
    // "first last" finds a name split over two columns. Words are lower-cased by
    // SearchTokens.Split and compared to lower-cased columns, which every provider translates.
    foreach (var term in SearchTokens.Split(search))
    {
        var digits = term.PhoneDigits();          // was search.PhoneDigits(): digits are now per word
        var matchDigits = digits.Length >= 3;

        currentQuery = from profile in currentQuery
                       where profile.FirstName.ToLower().Contains(term) || …
                             (matchDigits && profile.PhoneNumber.IndexOf(digits) >= 0) || …
                       select profile;
    }
    return this;
}
```

Phone digit matching moves **inside** the loop and uses the word's digits. A phone typed as
"(555) 123-4567" splits into "(555)" and "123-4567", and each still matches the stored digits.

The 14 shared queries are `CoreApiKeyQuery`, `CoreAuditLogQuery`, `CoreBackgroundTaskQuery`,
`CoreEmailLogQuery`, `CoreFeatureFlagQuery`, `CoreFileRecordQuery`, `CoreImportSessionQuery`,
`CoreNotificationQuery`, `CoreNotificationTemplateQuery`, `CoreOrganizationsQuery`, `CoreSettingsQuery`,
`CoreUserLoginHistoryQuery`, `CoreUserProfilesQuery` and `CoreWebhookSubscriptionQuery`. Each needs
`using …Shared.Utils.Core;`.

### 3. `SearchHighlighter`

- `SearchHighlightBuilder<T>` gains `IReadOnlyList<string> Tokens` (`SearchTokens.Split(Search)`).
- `Text()` highlights every token and merges the ranges. `Phone()` does the same, with each token's own
  digit match.
- New `SearchHighlighter.Merge(IEnumerable<HighlightRange>)` sorts the ranges and merges any that overlap
  or touch. For example, "ann" and "nab" in "Annabel" become one span.
- `FindText` and `FindDigits` are unchanged.

### 4. `RoleManagementService.GetRolesAsync`

```csharp
foreach (var term in SearchTokens.Split(search))
{
    query = query.Where(r =>
        r.Name!.ToLower().Contains(term) ||
        (r.Description != null && r.Description.ToLower().Contains(term)));
}
```

### 5. Docs

- `docs/Api.md`, the `search` row in the query-parameter table now reads: *"free-text filter,
  case-insensitive. Split into words (`SearchTokens.Split`); a row matches when **every** word occurs in
  **some** searched field"*.
- If DevCoreApp's `src/Server/Database/Core/CLAUDE.md` has a Search section, replace it with ThreadIQ's.

### 6. Client-side filters (if any)

Any Core page that filters an already-loaded list with `x.Contains(q, OrdinalIgnoreCase)` should use
`SearchTokens.Matches(q, field1, field2, …)`. In ThreadIQ every such filter was in product (`App`) pages.

## Affected shared surface

Listed in `scope`. As of this writing ThreadIQ has no `project-specific` fences inside any `Search()`
method. Check yours before applying.

## Source change

```
git show <change> -- src/Shared/Utils/Core src/Server/Database/Core/Data/Queries \
  src/Server/Services/Core tests/Server/Database/Core/SearchTokensTests.cs \
  tests/Server/Api/Core/Search docs/Api.md
```

Do **not** take: anything under an `App/` folder (the CRM, Newsletter and AI queries, `TagService`,
`WebConversionService`, the Mobile and Desktop App pages), `tests/Server/Api/App/…`, or ThreadIQ's
`CLAUDE.md` files. The diff is a reference, not a patch: namespaces carry a different product prefix.

## Verification

- `dotnet build`, then `dotnet test`.
- Port `SearchTokensTests` (Core.Tests) and the three new `SearchHighlighterTests` facts:
  `each_search_word_is_highlighted`, `overlapping_word_matches_merge_into_one_span` and
  `phone_words_typed_with_spaces_each_match_by_digits`.
- Manual: on the Users admin page, search "first last" for an existing user and confirm the row appears
  with both words highlighted. Search a role by a lower-cased fragment of its name.
