using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Shared.Model.Core.Files;
using System;
using System.IO;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.Files;

public interface IFileService
{
    Task<ServiceActionResult<FileRecordItem>> UploadAsync(
        Stream stream, string originalName, string contentType,
        string? entityType = null, string? entityId = null,
        Guid? organizationIdOverride = null);

    Task<ServiceActionResult<FileDownloadResult>> DownloadAsync(string filePublicId);

    /// <summary>The active files attached to a record (<c>EntityType</c> / <c>EntityId</c>), newest first.</summary>
    Task<ServiceActionResult<PagedList<FileRecordItem>>> GetByEntityAsync(string entityType, string entityId);

    /// <summary>
    /// A PNG scaled to fit inside <paramref name="size"/> × <paramref name="size"/>, or null when the file is
    /// not an image that can be resized. Cached in memory.
    /// </summary>
    Task<ServiceActionResult<byte[]?>> GetThumbnailAsync(string filePublicId, int size = 160);

    Task<ServiceActionResult<bool>> DeleteAsync(string filePublicId);

    Task<ServiceActionResult<string>> GetUrlAsync(string filePublicId, TimeSpan? expiry = null);
}
