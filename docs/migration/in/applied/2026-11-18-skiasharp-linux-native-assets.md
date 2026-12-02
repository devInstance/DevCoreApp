---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - Server.Services (Tentrie.Server.Services.csproj)
status: applied
related:
  - Tentrie #1315 Linux Support (feature/1315-linux-support)
---

# Add SkiaSharp's Linux native library

## Delivery & audit log — DevCoreApp

| Date | Event |
|---|---|
| 2026-12-02 | Delivered from Tentrie `out/`. |
| 2026-12-02 | Applied in DevCoreApp: `SkiaSharp.NativeAssets.Linux.NoDependencies` 3.* next to `SkiaSharp` in `DevCoreApp.Server.Services.csproj`. Publish output contains `runtimes/linux-x64/native/libSkiaSharp.so`. Not run on Linux. |

## Why

`Server.Services` references `SkiaSharp` for image resizing (`Core/Files/ImageResizer`, profile
photos in `UserProfileService`). The `SkiaSharp` package depends only on
`SkiaSharp.NativeAssets.Win32` and `SkiaSharp.NativeAssets.macOS` (checked in
`project.assets.json` for 3.119.4). On Linux, including the `mcr.microsoft.com/dotnet/aspnet`
images, the first resize throws `DllNotFoundException: libSkiaSharp`. It builds and starts fine,
then fails on the first photo upload.

## Proposed change

In the Services csproj, next to `SkiaSharp`:

```xml
<!-- SkiaSharp itself ships only Windows/macOS natives; without this, image resizing throws
     DllNotFoundException (libSkiaSharp) on Linux. NoDependencies: no fontconfig needed (no text rendering). -->
<PackageReference Include="SkiaSharp.NativeAssets.Linux.NoDependencies" Version="3.*" />
```

Use `NoDependencies` because the template only decodes, scales and encodes bitmaps. The plain
`SkiaSharp.NativeAssets.Linux` package would also require `libfontconfig` in the image. Keep the
version range in step with `SkiaSharp`; they release together.

## Verification

- `dotnet restore`, then check that `obj/project.assets.json` lists
  `SkiaSharp.NativeAssets.Linux.NoDependencies` at the same version as `SkiaSharp`.
- On Linux (or in the container): upload a profile photo and confirm the resized image is saved.
