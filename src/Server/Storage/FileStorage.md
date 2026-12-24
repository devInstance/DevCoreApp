# File Storage Configuration

File storage uses a provider-based architecture. The active provider is registered in `Program.cs` via a single extension method. File metadata is tracked in the `FileRecords` database table; physical files live in the configured storage backend.

## Provider Registration

`Program.cs` picks the provider from `StorageConfiguration:Provider` (`AddFileStorage`):

| `Provider` | Registration | Stores files in |
|---|---|---|
| `Local` (default) | `AddLocalFileStorage(configuration)` | A folder on disk (`BasePath`) |
| `S3` | `AddS3FileStorage(configuration)` | An S3 bucket, or any S3-compatible store (MinIO, Backblaze B2) |

An unknown value fails startup.

## Storage paths

Both providers name a new file with `StoragePathBuilder.NewPath` (`Processor/Core`):

```
2026/03/03/6c9f43285cb847cb9f1e0b6a2d4c8e11_report.csv
yyyy/MM/dd/{random 32 hex}_{sanitized original name}
```

- Always `/`-separated, on every OS. It is the S3 object key as-is, and a path written on Windows
  resolves on Linux. Paths stored by older versions with `\` still resolve (`Normalize`).
- The original name comes from the client and is untrusted. Only letters, digits, `.`, `-`, `_`
  survive; directory parts and leading dots are dropped, and the name is cut to 100 characters.
  The real original name is kept in `FileRecords.OriginalName` for downloads.
- The local provider also refuses any stored path that resolves outside `BasePath`.

## Local File Storage (Default)

Stores files on disk under `BasePath`, date-partitioned:

```
App_Data/file-storage/
  2026/
    03/
      03/
        6c9f43285cb847cb9f1e0b6a2d4c8e11_report.csv
```

```json
{
  "StorageConfiguration": {
    "Provider": "Local",
    "BasePath": "App_Data/file-storage"
  }
}
```

| Key | Default | Description |
|-----|---------|-------------|
| `BasePath` | `{CurrentDirectory}/App_Data/file-storage` | Root directory. Relative paths resolve against the working directory. Created if missing. |
| `BaseUrl` | *(none)* | Optional base URL for `GetUrlAsync()`. If omitted, returns the raw storage path. |

**Never put `BasePath` under `wwwroot`.** The static-file middleware serves the web root to
anyone, so files there can be downloaded without signing in, bypassing `/api/files`. (Earlier
template versions defaulted to `wwwroot/file-storage`; move existing files when upgrading.)
In a container, mount `BasePath` as a volume, or use S3.

## S3 File Storage

Stores each file as an object in one private bucket. Uses `AWSSDK.S3`.

```json
{
  "StorageConfiguration": {
    "Provider": "S3",
    "BucketName": "devcoreapp-prod-files",
    "Region": "us-east-2"
  }
}
```

| Key | Default | Description |
|-----|---------|-------------|
| `BucketName` | *(required)* | The bucket. Keep Block Public Access on. |
| `Region` | `us-east-1` | Bucket region; also the signing region for `ServiceUrl`. |
| `ServiceUrl` | *(none)* | Endpoint of an S3-compatible store, e.g. `http://localhost:9000` for MinIO. Turns on path-style addressing. |
| `BaseUrl` | *(none)* | Public base URL (a CDN in front of the bucket). When set, `GetUrlAsync` returns `{BaseUrl}/{key}`. |
| `UrlExpiryMinutes` | `5` | Lifetime of pre-signed URLs when the caller passes no expiry. |

**Credentials are never in configuration.** The SDK's default chain supplies them: the EC2
instance role (IMDSv2) in production; `AWS_ACCESS_KEY_ID` / `AWS_SECRET_ACCESS_KEY` environment
variables for MinIO or local testing; or an AWS CLI profile.

**Downloads.** `/api/files/{id}/download` streams the object through the app. `GetUrlAsync`
returns a pre-signed GET URL valid for `expiry` (or `UrlExpiryMinutes`), so the bucket itself
stays private.

**Bucket setup (production).** Versioning on (recovers overwritten or deleted files), SSE-S3
encryption, a lifecycle rule expiring noncurrent versions after 30 days. The app's role needs
`s3:PutObject`, `s3:GetObject`, `s3:DeleteObject` and `s3:ListBucket` on this bucket only.

**Testing.** `S3FileStorageProviderTests` runs the provider contract against a real store when
`DEVCOREAPP_TEST_S3_SERVICEURL` is set (plus `AWS_ACCESS_KEY_ID` / `AWS_SECRET_ACCESS_KEY`);
otherwise it is skipped.

## Runtime Settings (via Settings Table)

These are managed through the admin Settings page at runtime and stored in the `Settings` database table. They take effect immediately without restart.

| Category | Key | Type | Default | Description |
|----------|-----|------|---------|-------------|
| `Storage` | `MaxFileSizeBytes` | `long` | `10485760` (10 MB) | Maximum upload size in bytes. Files exceeding this are rejected. |
| `Storage` | `AllowedContentTypes` | `string` | `*` | Comma-separated MIME types (e.g., `text/csv,application/pdf`). `*` allows all types. |
| `Storage` | `SoftDelete` | `bool` | `false` | When `true`, `DeleteAsync` marks the record inactive instead of removing the file from disk. |

## Adding a New Storage Provider

1. Create a new project under `src/Server/Storage/` (follow the Local/S3 structure).

2. Implement `IFileStorageProvider`:

```csharp
public interface IFileStorageProvider
{
    Task<FileUploadResult> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken ct = default);
    Task<Stream> DownloadAsync(string storagePath, CancellationToken ct = default);
    Task DeleteAsync(string storagePath, CancellationToken ct = default);
    Task<string> GetUrlAsync(string storagePath, TimeSpan? expiry = null, CancellationToken ct = default);
    Task<bool> ExistsAsync(string storagePath, CancellationToken ct = default);
}
```

`UploadAsync` must return a `FileUploadResult` with `Success`, `StoragePath` (provider-specific path string), and `SizeBytes`.

   Name new files with `StoragePathBuilder.NewPath` so stored paths stay provider-neutral.

3. Create a `ConfigurationExtensions.cs` with an `Add{Provider}FileStorage` method that reads from `StorageConfiguration` and registers the provider as `IFileStorageProvider`.

4. Reference the new project from `DevCoreApp.Server.Services.csproj` and add its `Provider` value to `AddFileStorage` in `Program.cs`.

5. Add a subclass of `FileStorageProviderContractTests` (`tests/Server/Api/Core/Storage`) so the new provider passes the same contract.

## Service Layer

`IFileService` (`src/Server/Services/Core/Files/`) wraps the provider with business logic:

- **Validation** — checks content type and file size against runtime Settings before upload
- **Organization scoping** — sets `OrganizationId` on every `FileRecord` from `IOperationContext`
- **Entity linking** — optional `entityType`/`entityId` parameters associate files with domain records
- **Soft delete** — controlled by the `Storage:SoftDelete` setting
- **Thumbnails** — cached in memory for four hours. Whether the caller may see the file is checked on every request. Images with
  more than 50 million pixels are not decoded

## API Endpoints

All endpoints require authentication (`[Authorize]`).

```
POST   /api/files/upload                Upload a file (multipart form: file, entityType?, entityId?)
                                        Returns: FileRecordItem

GET    /api/files/{publicId}/download   Download a file
                                        Returns: file stream

DELETE /api/files/{publicId}            Delete a file (soft or hard per settings)
                                        Returns: bool

GET    /api/files/{publicId}/content    The file for an <img>. PNG, JPEG, GIF, WebP and BMP are shown inline;
                                        everything else is sent as a download, because an uploaded HTML or SVG
                                        file would run its scripts on the application's own address

GET    /api/files/{publicId}/thumbnail  PNG thumbnail; 404 when the file is not an image that can be read
                                        Query: size (1 to 512, default 160)

GET    /api/files/entity/{type}/{id}    Files attached to one record
                                        Returns: PagedList<FileRecordItem>

GET    /api/files/{publicId}/url        Get a shareable URL
                                        Query: expiryMinutes?
                                        Returns: URL string
```

## Project Structure

```
src/Server/Storage/
  Processor/                          # Abstractions (IFileStorageProvider, FileUploadResult, StorageConfiguration, StoragePathBuilder)
    StorageProcessor.csproj
  Local/                              # Local disk provider
    Core/LocalFileStorageProvider.cs
    ConfigurationExtensions.cs
    StorageProcessor.Local.csproj
  S3/                                 # AWS S3 / S3-compatible provider
    Core/S3FileStorageProvider.cs
    Core/S3StorageOptions.cs
    ConfigurationExtensions.cs
    StorageProcessor.S3.csproj

src/Server/Services/Core/Files/      # Business logic
  IFileService.cs
  FileService.cs
  FileDownloadResult.cs

src/Server/Database/Core/
  Models/Files/FileRecord.cs          # Entity (DatabaseEntityObject + IOrganizationScoped)
  Data/Queries/IFileRecordQuery.cs    # Query interface
  Data/Queries/BasicsImplementation/CoreFileRecordQuery.cs
  Data/Decorators/FileRecordDecorators.cs

src/Shared/Model/Core/Files/
  FileRecordItem.cs                   # ViewModel

src/Server/Api/
  Controllers/FileController.cs       # API endpoints
```
