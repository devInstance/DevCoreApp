using System;
using Amazon.S3;
using Amazon.S3.Model;
using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using DevInstance.DevCoreApp.Server.StorageProcessor.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Storage;

/// <summary>
/// Runs the provider contract against a real S3-compatible store. Skipped unless
/// <c>DEVCOREAPP_TEST_S3_SERVICEURL</c> is set, e.g. a local SeaweedFS (accepts any keys):
/// <code>
/// docker run -d -p 8333:8333 chrislusf/seaweedfs:4.50 server -s3 -dir=/data
/// DEVCOREAPP_TEST_S3_SERVICEURL=http://localhost:8333
/// AWS_ACCESS_KEY_ID=local AWS_SECRET_ACCESS_KEY=local-secret
/// </code>
/// The bucket (<c>DEVCOREAPP_TEST_S3_BUCKET</c>, default <c>devcoreapp-tests</c>) is created when missing.
/// </summary>
public class S3FileStorageProviderTests : FileStorageProviderContractTests
{
    private const string ServiceUrlVariable = "DEVCOREAPP_TEST_S3_SERVICEURL";

    protected override IFileStorageProvider CreateProvider()
    {
        var serviceUrl = Environment.GetEnvironmentVariable(ServiceUrlVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(serviceUrl), $"{ServiceUrlVariable} is not set; no S3-compatible store to test against.");

        var bucket = Environment.GetEnvironmentVariable("DEVCOREAPP_TEST_S3_BUCKET") ?? "devcoreapp-tests";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
            {
                ["StorageConfiguration:Provider"] = "S3",
                ["StorageConfiguration:BucketName"] = bucket,
                ["StorageConfiguration:Region"] = "us-east-1",
                ["StorageConfiguration:ServiceUrl"] = serviceUrl,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddS3FileStorage(configuration);
        var provider = services.BuildServiceProvider();

        var s3 = provider.GetRequiredService<IAmazonS3>();
        try
        {
            s3.PutBucketAsync(new PutBucketRequest { BucketName = bucket }).GetAwaiter().GetResult();
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists")
        {
        }

        return provider.GetRequiredService<IFileStorageProvider>();
    }
}
