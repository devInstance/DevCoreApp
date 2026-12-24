using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using DevInstance.DevCoreApp.Server.StorageProcessor.Core;

namespace DevInstance.DevCoreApp.Server.StorageProcessor.Local.Core
{
    /// <summary>
    /// Stores files on the local disk under <see cref="StorageConfiguration.BasePath"/>.
    /// Keep that folder outside <c>wwwroot</c>: anything under the web root is served by the
    /// static-file middleware to anyone, bypassing <c>/api/files</c> authorization.
    /// </summary>
    public class LocalFileStorageProvider : IFileStorageProvider
    {
        private readonly StorageConfiguration _config;
        private readonly string _root;

        public LocalFileStorageProvider(StorageConfiguration config)
        {
            _config = config;
            _root = Path.GetFullPath(_config.BasePath);

            if (!Directory.Exists(_root))
            {
                Directory.CreateDirectory(_root);
            }
        }

        public string Name => "Local";

        public async Task<FileUploadResult> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken ct = default)
        {
            try
            {
                var storagePath = StoragePathBuilder.NewPath(fileName, DateTime.UtcNow);
                var fullPath = ResolveFullPath(storagePath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

                using var fileStream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write);
                await stream.CopyToAsync(fileStream, ct);

                return new FileUploadResult
                {
                    Success = true,
                    StoragePath = storagePath,
                    SizeBytes = fileStream.Length
                };
            }
            catch (Exception ex)
            {
                return new FileUploadResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        public Task<Stream> DownloadAsync(string storagePath, CancellationToken ct = default)
        {
            var fullPath = ResolveFullPath(storagePath);

            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException($"File not found: {storagePath}");
            }

            Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read);
            return Task.FromResult(stream);
        }

        public Task DeleteAsync(string storagePath, CancellationToken ct = default)
        {
            var fullPath = ResolveFullPath(storagePath);

            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            return Task.CompletedTask;
        }

        public Task<string> GetUrlAsync(string storagePath, TimeSpan? expiry = null, CancellationToken ct = default)
        {
            var normalized = StoragePathBuilder.Normalize(storagePath);

            if (string.IsNullOrEmpty(_config.BaseUrl))
            {
                return Task.FromResult(normalized);
            }

            var url = $"{_config.BaseUrl.TrimEnd('/')}/{normalized}";
            return Task.FromResult(url);
        }

        public Task<bool> ExistsAsync(string storagePath, CancellationToken ct = default)
        {
            var fullPath = ResolveFullPath(storagePath);
            return Task.FromResult(File.Exists(fullPath));
        }

        /// <summary>
        /// Maps a stored ('/'- or legacy '\'-separated) path onto the OS path under the root, and
        /// refuses any path that would resolve outside it.
        /// </summary>
        private string ResolveFullPath(string storagePath)
        {
            var segments = StoragePathBuilder.Normalize(storagePath)
                .Split('/', StringSplitOptions.RemoveEmptyEntries);
            var fullPath = Path.GetFullPath(Path.Combine(_root, Path.Combine(segments)));

            var rootWithSeparator = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(rootWithSeparator, StringComparison.Ordinal))
            {
                throw new UnauthorizedAccessException($"Storage path '{storagePath}' resolves outside the storage root.");
            }

            return fullPath;
        }
    }
}
