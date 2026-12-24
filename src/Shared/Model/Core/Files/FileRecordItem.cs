using DevInstance.WebServiceToolkit.Common.Model;
using System;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Files;

public class FileRecordItem : IModelItem
{
    public string Id { get; set; }

    public string FileName { get; set; } = string.Empty;
    public string OriginalName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string StorageProvider { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public DateTime CreateDate { get; set; }
    public DateTime UpdateDate { get; set; }

    /// <summary>True when the file has a thumbnail and can be shown inline.</summary>
    public bool IsImage => IsRasterImage(ContentType);

    /// <summary>
    /// Formats that browsers show and the server can resize. A fixed list, so SVG is out: it can carry scripts, and
    /// the resizer cannot read it.
    /// </summary>
    public static bool IsRasterImage(string contentType) =>
        contentType?.ToLowerInvariant() is "image/png" or "image/jpeg" or "image/gif" or "image/webp" or "image/bmp";
}
