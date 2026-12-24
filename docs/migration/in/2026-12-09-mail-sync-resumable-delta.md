---
origin: ThreadIQ
targets: [DevCoreApp]
scope:
  - Server.Integrations.Email.Core.MailSyncPage                 # new optional Checkpoint
  - Server.Integrations.Email.Graph.Core.IGraphMailClient        # StartDeltaAsync replaces SeedDeltaAsync + ListSinceAsync
  - Server.Integrations.Email.Graph.Core.GraphMailClient         # filtered delta start, odata.maxpagesize=50
  - Server.Integrations.Email.Graph.Core.GraphMailProvider       # checkpoints, filtered start + fallback, no-delta-link failure
  - Server.Integrations.Email.Graph.Core.GraphSyncCursor         # FromWatermark keeps phase + next link
status: pending
change: "<fill in the #1363 commit SHA once it is on main>"
related:
  - ThreadIQ issue #1363 "Email doesn't sync. There are skiped email"
  - docs/email-integration-remaining-work.md, section "#1363"
---

# Mail delta sync: resumable runs, filtered start instead of `$deltatoken=latest`

## Delivery & audit log — DevCoreApp

| Date | Event |
|---|---|
| 2026-12-09 | Authored in ThreadIQ `out/` under `#1363`. Not yet delivered. |

## Why

In production no recurring mail sync ever saved a watermark. A first sync "seeded" each folder with
`$deltatoken=latest`, which did not finish within one run: the run paged the Inbox until the caller's
page budget ran out. The adapter emits the watermark only after Sent Items, so the caller saved
nothing, every run started over, and Sent Items was never read.

## What changes in the shared code

- `MailSyncPage.Checkpoint` — optional, set on every page that is not the last: a watermark that
  resumes from the next page. Callers persist `page.Watermark ?? page.Checkpoint` after each page.
  An adapter that leaves it null keeps the old behaviour (an unfinished run restarts).
- `IGraphMailClient.StartDeltaAsync(token, folder, receivedSinceUtc?)` replaces `SeedDeltaAsync` and
  `ListSinceAsync`: one delta round trip filtered `receivedDateTime ge <since>`, ending in a delta
  link scoped to that window. `GraphMailProvider` falls back to an unfiltered start on a 400.
- Every delta request sends `Prefer: odata.maxpagesize=50` (Graph's default is 10).
- `GraphSyncCursor.FromWatermark` keeps `Phase` and `NextLink`, which is what makes a checkpoint resume.
- A folder round trip that ends with no delta link now throws instead of re-seeding.

The caller side (`MailSyncService`) is product code; DevCoreApp's equivalent caller, if any, needs the
per-page save to benefit.
