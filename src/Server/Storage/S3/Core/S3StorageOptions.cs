using System;

namespace DevInstance.DevCoreApp.Server.StorageProcessor.S3.Core
{
    /// <summary>
    /// Settings for <see cref="S3FileStorageProvider"/>, read from the <c>StorageConfiguration</c>
    /// section. There are deliberately no credential settings: the AWS SDK's default chain supplies
    /// them — the EC2 instance role in production, <c>AWS_ACCESS_KEY_ID</c> /
    /// <c>AWS_SECRET_ACCESS_KEY</c> environment variables for MinIO in development.
    /// </summary>
    public class S3StorageOptions
    {
        /// <summary>Bucket that holds the files. Required. Keep it private (Block Public Access on).</summary>
        public string BucketName { get; set; } = string.Empty;

        /// <summary>AWS region of the bucket, e.g. <c>us-east-2</c>. Also the signing region for <see cref="ServiceUrl"/>.</summary>
        public string Region { get; set; } = "us-east-1";

        /// <summary>
        /// Endpoint of an S3-compatible store (MinIO, Backblaze B2, …), e.g. <c>http://localhost:9000</c>.
        /// Empty for AWS S3. When set, path-style addressing is used.
        /// </summary>
        public string ServiceUrl { get; set; }

        /// <summary>
        /// Optional public base URL (a CDN in front of the bucket). When set, <c>GetUrlAsync</c>
        /// returns <c>{BaseUrl}/{key}</c>; when empty it returns a short-lived pre-signed URL.
        /// </summary>
        public string BaseUrl { get; set; }

        /// <summary>Lifetime of a pre-signed URL when the caller passes no expiry.</summary>
        public TimeSpan DefaultUrlExpiry { get; set; } = TimeSpan.FromMinutes(5);
    }
}
