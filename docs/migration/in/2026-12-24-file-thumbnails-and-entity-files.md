---
origin: ThreadIQ
targets: [DevCoreApp]
scope:
  - Server.Services.Core.Files.IFileService, FileService    # GetByEntityAsync, GetThumbnailAsync
  - Server.Api.Core.Controllers.FileController              # content, thumbnail, entity routes
  - Shared.Model.Core.Files.FileRecordItem                  # IsImage
status: pending
change: "ThreadIQ fa3c274"
related:
  - 2026-11-18-storage-path-and-s3-provider.md   # apply first
---

# Image thumbnails, inline file content, and files listed by entity

_Written at the hub on 2026-12-24 from ThreadIQ's code. ThreadIQ never sent a document for this._

## Proposed change

| Route | Returns |
|---|---|
| `GET api/files/{id}/content` | The file inline, for an `<img>` source |
| `GET api/files/{id}/thumbnail?size=160` | A PNG, or 404 when the file is not an image that can be resized. Size 1 to 512 |
| `GET api/files/entity/{type}/{id}` | Active files attached to a record |

Thumbnails are cached in memory for four hours under a key that includes the caller's organization, and sent
with `Cache-Control: private`. A broken image gives 404, not an error.

**Change on the way in:** ThreadIQ's `content` route serves any type inline on the application's own origin,
so an uploaded HTML or SVG file would run as a script there. Serve only raster images inline and send
everything else as a download.

## Verification

Tests: thumbnail of an image, of a PDF, of a file in another organization; inline HTML comes back as a download.
