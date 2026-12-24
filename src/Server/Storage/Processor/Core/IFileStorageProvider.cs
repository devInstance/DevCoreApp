using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.StorageProcessor.Core
{
    public interface IFileStorageProvider
    {
        /// <summary>Stored with each file record (<c>FileRecord.StorageProvider</c>), so it says where the file is.</summary>
        string Name { get; }

        Task<FileUploadResult> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken ct = default);
        Task<Stream> DownloadAsync(string storagePath, CancellationToken ct = default);
        Task DeleteAsync(string storagePath, CancellationToken ct = default);
        Task<string> GetUrlAsync(string storagePath, TimeSpan? expiry = null, CancellationToken ct = default);
        Task<bool> ExistsAsync(string storagePath, CancellationToken ct = default);
    }
}
