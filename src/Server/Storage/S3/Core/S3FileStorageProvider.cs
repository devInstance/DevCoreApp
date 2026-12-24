using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

using Amazon.S3;
using Amazon.S3.Model;
using DevInstance.DevCoreApp.Server.StorageProcessor.Core;

namespace DevInstance.DevCoreApp.Server.StorageProcessor.S3.Core
{
    /// <summary>
    /// Stores files as objects in one S3 (or S3-compatible) bucket. The object key is the
    /// storage path from <see cref="StoragePathBuilder"/> (<c>yyyy/MM/dd/{random}_{name}</c>), so
    /// <c>FileRecords.StoragePath</c> means the same thing for every provider.
    /// The bucket stays private: downloads go through <c>/api/files</c> or a short-lived pre-signed URL.
    /// </summary>
    public class S3FileStorageProvider : IFileStorageProvider
    {
        private readonly IAmazonS3 _s3;
        private readonly S3StorageOptions _options;

        public S3FileStorageProvider(IAmazonS3 s3, S3StorageOptions options)
        {
            _s3 = s3;
            _options = options;
        }

        public string Name => "S3";

        public async Task<FileUploadResult> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken ct = default)
        {
            try
            {
                var key = StoragePathBuilder.NewPath(fileName, DateTime.UtcNow);

                // PutObject needs the length up front; buffer the rare non-seekable stream.
                var body = stream;
                MemoryStream buffer = null;
                if (!stream.CanSeek)
                {
                    buffer = new MemoryStream();
                    await stream.CopyToAsync(buffer, ct);
                    buffer.Position = 0;
                    body = buffer;
                }

                using (buffer)
                {
                    var size = body.Length - body.Position;
                    await _s3.PutObjectAsync(new PutObjectRequest
                    {
                        BucketName = _options.BucketName,
                        Key = key,
                        InputStream = body,
                        AutoCloseStream = false,
                        ContentType = string.IsNullOrEmpty(contentType) ? "application/octet-stream" : contentType
                    }, ct);

                    return new FileUploadResult
                    {
                        Success = true,
                        StoragePath = key,
                        SizeBytes = size
                    };
                }
            }
            catch (AmazonS3Exception ex)
            {
                return new FileUploadResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        public async Task<Stream> DownloadAsync(string storagePath, CancellationToken ct = default)
        {
            try
            {
                // The response stream owns the HTTP connection; disposing it (the caller does)
                // releases the response too.
                var response = await _s3.GetObjectAsync(_options.BucketName, ToKey(storagePath), ct);
                return response.ResponseStream;
            }
            catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                throw new FileNotFoundException($"File not found: {storagePath}", ex);
            }
        }

        public async Task DeleteAsync(string storagePath, CancellationToken ct = default)
        {
            // Idempotent: deleting a missing key succeeds, like the local provider.
            await _s3.DeleteObjectAsync(_options.BucketName, ToKey(storagePath), ct);
        }

        public async Task<string> GetUrlAsync(string storagePath, TimeSpan? expiry = null, CancellationToken ct = default)
        {
            var key = ToKey(storagePath);

            if (!string.IsNullOrEmpty(_options.BaseUrl))
            {
                return $"{_options.BaseUrl.TrimEnd('/')}/{key}";
            }

            var request = new GetPreSignedUrlRequest
            {
                BucketName = _options.BucketName,
                Key = key,
                Verb = HttpVerb.GET,
                Expires = DateTime.UtcNow.Add(expiry ?? _options.DefaultUrlExpiry),
                Protocol = !string.IsNullOrEmpty(_options.ServiceUrl) &&
                           _options.ServiceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    ? Protocol.HTTP
                    : Protocol.HTTPS
            };

            return await _s3.GetPreSignedURLAsync(request);
        }

        public async Task<bool> ExistsAsync(string storagePath, CancellationToken ct = default)
        {
            try
            {
                await _s3.GetObjectMetadataAsync(_options.BucketName, ToKey(storagePath), ct);
                return true;
            }
            catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }
        }

        private static string ToKey(string storagePath) => StoragePathBuilder.Normalize(storagePath).TrimStart('/');
    }
}
