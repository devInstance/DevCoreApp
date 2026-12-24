using System;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using DevInstance.DevCoreApp.Server.StorageProcessor.S3.Core;

namespace DevInstance.DevCoreApp.Server.StorageProcessor.S3
{
    public static class ConfigurationExtensions
    {
        /// <summary>
        /// Registers <see cref="S3FileStorageProvider"/> from the <c>StorageConfiguration</c> section:
        /// <c>BucketName</c> (required), <c>Region</c>, <c>ServiceUrl</c> (MinIO / S3-compatible),
        /// <c>BaseUrl</c> (optional CDN), <c>UrlExpiryMinutes</c>. Credentials come from the AWS
        /// default chain (instance role, environment variables, profile) — never from config.
        /// </summary>
        public static void AddS3FileStorage(this IServiceCollection services, IConfiguration configuration)
        {
            var section = configuration.GetSection("StorageConfiguration");
            var options = new S3StorageOptions
            {
                BucketName = section["BucketName"] ?? string.Empty,
                Region = section["Region"] ?? "us-east-1",
                ServiceUrl = section["ServiceUrl"],
                BaseUrl = section["BaseUrl"]
            };
            if (int.TryParse(section["UrlExpiryMinutes"], out var minutes) && minutes > 0)
            {
                options.DefaultUrlExpiry = TimeSpan.FromMinutes(minutes);
            }

            if (string.IsNullOrWhiteSpace(options.BucketName))
            {
                throw new InvalidOperationException("StorageConfiguration:BucketName is required when StorageConfiguration:Provider is S3.");
            }

            services.AddSingleton(options);
            services.AddSingleton<IAmazonS3>(_ => CreateClient(options));
            services.AddSingleton<IFileStorageProvider, S3FileStorageProvider>();
        }

        private static IAmazonS3 CreateClient(S3StorageOptions options)
        {
            var config = new AmazonS3Config();

            if (string.IsNullOrEmpty(options.ServiceUrl))
            {
                config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
            }
            else
            {
                // S3-compatible store: explicit endpoint, path-style URLs (no bucket DNS), and
                // checksums only where S3 requires them — not every compatible store accepts the
                // SDK's newer default integrity headers.
                config.ServiceURL = options.ServiceUrl;
                config.AuthenticationRegion = options.Region;
                config.ForcePathStyle = true;
                config.RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED;
                config.ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED;
            }

            return new AmazonS3Client(config);
        }
    }
}
