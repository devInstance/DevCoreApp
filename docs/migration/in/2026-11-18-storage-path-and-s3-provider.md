---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - Server.StorageProcessor.Core.StoragePathBuilder
  - Server.StorageProcessor.Local.Core.LocalFileStorageProvider
  - Server.StorageProcessor.Local.ConfigurationExtensions
  - Server.StorageProcessor.S3.Core.S3FileStorageProvider
  - Server.StorageProcessor.S3.Core.S3StorageOptions
  - Server.StorageProcessor.S3.ConfigurationExtensions
  - Server.Api.Program
  - Server.Api.appsettings
status: pending
related:
  - Tentrie #1315 Linux Support (feature/1315-linux-support)
  - src/Server/Storage/FileStorage.md
---

# File storage: uploads out of wwwroot, safe storage paths, working S3 provider

## Why

Three problems in the template's file storage, all security or portability issues:

1. **Uploads are publicly served.** `appsettings.json` sets
   `StorageConfiguration:BasePath = "wwwroot/file-storage"`, and `UseStaticFiles()` serves the web
   root. Verified in Tentrie: a file at `wwwroot/file-storage/probe/x.txt` comes back with
   `GET /file-storage/probe/x.txt` → **200 to an anonymous request**. Anyone with a file's path can
   read it, bypassing `/api/files` authorization and organization scoping.
2. **Path traversal in the local provider.** The stored path was
   `Path.Combine(date, $"{guid}_{fileName}")`, with `fileName` taken straight from the multipart
   upload (`IFormFile.FileName`, which the client controls). A name such as
   `../../../../etc/x` escapes `BasePath`.
3. **Paths aren't portable.** On Windows `Path.Combine("2026/03/03", name)` stores
   `2026/03/03\{guid}_name`. On Linux `\` is an ordinary character, so the file isn't found
   after moving to a Linux host.

Also, the S3 provider was a stub that threw `NotImplementedException` everywhere, and there was
no way to pick a provider from configuration.

## Proposed change

1. **`Server.StorageProcessor.Core.StoragePathBuilder`** (new, static):
    - `NewPath(fileName, utcNow)` → `yyyy/MM/dd/{Guid:N}_{SanitizeFileName(fileName)}`, always `/`.
    - `SanitizeFileName`: keeps only the last path segment (either separator); keeps
      `[A-Za-z0-9._-]` and replaces everything else with `_`; trims leading dots; empty becomes
      `file`; cuts to 100 characters, keeping an extension of up to 16 characters.
    - `Normalize(path)` → replaces `\` with `/`, for paths stored by older versions.
2. **`LocalFileStorageProvider`**:
    - Uses `NewPath` and `FileMode.CreateNew`.
    - Resolves every stored path through one `ResolveFullPath`: normalize, split on `/`, combine
      under `Path.GetFullPath(BasePath)`, and throw `UnauthorizedAccessException` if the result
      is outside the root.
    - `GetUrlAsync` returns the normalized path.
3. **Local default path**: `ConfigurationExtensions` defaults to
   `{CurrentDirectory}/App_Data/file-storage`. `appsettings.json` sets
   `"Provider": "Local", "BasePath": "App_Data/file-storage"`, and `.gitignore` adds
   `**/App_Data/`. Don't ignore a bare `storage/`: Git on Windows matches it case-insensitively
   against `src/Server/Storage/`.
4. **S3 provider** (`StorageProcessor.S3.csproj` adds `AWSSDK.S3`, 4.1.x):
    - `S3StorageOptions`: `BucketName` (required), `Region` (default `us-east-1`), `ServiceUrl`,
      `BaseUrl`, `DefaultUrlExpiry` (5 min). No credential properties.
    - `S3FileStorageProvider(IAmazonS3, S3StorageOptions)`, with the key = `NewPath(...)`:
        - Upload: `PutObject` with `AutoCloseStream = false`, buffering non-seekable streams.
        - Download: `GetObject().ResponseStream`; 404 throws `FileNotFoundException`, like Local.
        - Delete: `DeleteObject`, which is idempotent.
        - Exists: `GetObjectMetadata`; 404 returns false.
        - Url: `{BaseUrl}/{key}` if set, else `GetPreSignedURLAsync` (HTTP protocol when
          `ServiceUrl` is http).
    - `AddS3FileStorage(configuration)`:
        - reads the `StorageConfiguration` section (`UrlExpiryMinutes` too) and throws if
          `BucketName` is empty
        - registers a singleton `IAmazonS3` and `IFileStorageProvider`
        - the client uses the default credential chain: instance role, env vars, profile
        - with `ServiceUrl`: sets `ServiceURL` and `AuthenticationRegion`, `ForcePathStyle = true`,
          and request/response checksums `WHEN_REQUIRED` (not every S3-compatible store accepts
          the SDK v4 default checksum headers)
5. **Provider switch**: `Server.Services` references `StorageProcessor.S3`. `Program.cs` replaces
   `builder.Services.AddLocalFileStorage(...)` with a private `AddFileStorage(services,
   configuration)` that picks `S3` or `Local` (default) from `StorageConfiguration:Provider`, and
   throws on anything else.
6. **Tests** (`tests/Server/Api/Core/Storage/`):
    - an abstract `FileStorageProviderContractTests`: round trip, `/`-path shape, traversal names
      stay inside the store, exists after delete, delete of a missing key, download of a missing
      key throws `FileNotFoundException`, URL
    - `LocalFileStorageProviderTests`, with extra checks: the stored path stays under the root,
      an outside path is refused, legacy `\` paths resolve
    - `S3FileStorageProviderTests`, skipped unless `TENTRIE_TEST_S3_SERVICEURL` is set; rename
      the variable per fork
    - `StoragePathBuilderTests`

## Affected shared surface

Everything in `scope` above, plus `src/Server/Storage/FileStorage.md` (rewritten provider
sections). `Server.Services` csproj gains the S3 project reference.

**Upgrading an existing install:** move files from `wwwroot/file-storage` to the new `BasePath`.
`FileRecords.StoragePath` values stay valid, including legacy `\` ones.

## Verification

- `dotnet build`, then `dotnet test --filter FullyQualifiedName~Core.Storage`. The Local and
  path-builder tests pass; the S3 tests are skipped.
- Against MinIO or a real bucket: set `TENTRIE_TEST_S3_SERVICEURL`, `AWS_ACCESS_KEY_ID`,
  `AWS_SECRET_ACCESS_KEY` and run the same filter.
- With the app running: `GET /file-storage/...` for an uploaded file is no longer served.

## Open questions

- Tentrie could not run the S3 contract tests: no Docker on the dev machine, and MinIO no longer
  publishes free server binaries. Whoever has Docker or a test bucket should run them once before
  fanning this out.
