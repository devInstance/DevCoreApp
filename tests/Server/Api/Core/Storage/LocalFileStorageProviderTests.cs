using System;
using System.IO;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using DevInstance.DevCoreApp.Server.StorageProcessor.Local.Core;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Storage;

public class LocalFileStorageProviderTests : FileStorageProviderContractTests, IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "devcoreapp-storage-tests", Guid.NewGuid().ToString("N"));

    protected override IFileStorageProvider CreateProvider()
        => new LocalFileStorageProvider(new StorageConfiguration { Provider = "Local", BasePath = _root });

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Name_IsStoredWithEachFile() => Assert.Equal("Local", CreateProvider().Name);

    [Fact]
    public async Task StoredPath_ResolvesInsideTheRoot()
    {
        var provider = CreateProvider();

        var result = await provider.UploadAsync(new MemoryStream(new byte[] { 1 }), "../../escape.bin", "application/octet-stream");

        var fullPath = Path.GetFullPath(Path.Combine(_root, result.StoragePath!));
        Assert.StartsWith(Path.GetFullPath(_root), fullPath);
        Assert.True(File.Exists(fullPath));
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("2026/01/01/../../../../outside.txt")]
    public async Task StoredPathPointingOutsideTheRoot_IsRefused(string storagePath)
    {
        var provider = CreateProvider();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => provider.ExistsAsync(storagePath));
    }

    [Fact]
    public async Task LegacyBackslashPath_StillResolves()
    {
        // Paths written on Windows by older versions mixed '/' and '\'.
        var provider = CreateProvider();
        var result = await provider.UploadAsync(new MemoryStream(new byte[] { 1 }), "a.txt", "text/plain");
        var legacy = result.StoragePath!.Replace('/', '\\');

        Assert.True(await provider.ExistsAsync(legacy));
    }
}
