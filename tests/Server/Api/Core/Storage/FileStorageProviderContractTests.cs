using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Storage;

/// <summary>
/// Behaviour every <see cref="IFileStorageProvider"/> must share, so <c>FileRecords.StoragePath</c>
/// means the same thing whichever provider wrote it. Each provider gets a subclass.
/// </summary>
public abstract class FileStorageProviderContractTests
{
    /// <summary>Creates the provider under test; may skip the test when its backend is unavailable.</summary>
    protected abstract IFileStorageProvider CreateProvider();

    private static MemoryStream Content(string text) => new(Encoding.UTF8.GetBytes(text));

    private static async Task<string> ReadAllAsync(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    [Fact]
    public async Task Upload_ThenDownload_RoundTripsTheContent()
    {
        var provider = CreateProvider();

        var result = await provider.UploadAsync(Content("hello storage"), "notes.txt", "text/plain");

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(13, result.SizeBytes);
        await using var download = await provider.DownloadAsync(result.StoragePath!);
        Assert.Equal("hello storage", await ReadAllAsync(download));
    }

    [Fact]
    public async Task Upload_ReturnsForwardSlashPathWithDatePrefix()
    {
        var provider = CreateProvider();

        var result = await provider.UploadAsync(Content("x"), "report.csv", "text/csv");

        Assert.True(result.Success, result.ErrorMessage);
        Assert.DoesNotContain('\\', result.StoragePath!);
        Assert.Matches(@"^\d{4}/\d{2}/\d{2}/[0-9a-f]{32}_report\.csv$", result.StoragePath!);
    }

    [Theory]
    [InlineData("../../../evil.txt")]
    [InlineData("..\\..\\..\\evil.txt")]
    [InlineData("/etc/passwd")]
    public async Task Upload_WithTraversalInFileName_StaysInsideTheStore(string fileName)
    {
        var provider = CreateProvider();

        var result = await provider.UploadAsync(Content("x"), fileName, "text/plain");

        Assert.True(result.Success, result.ErrorMessage);
        Assert.DoesNotContain("..", result.StoragePath!);
        Assert.True(await provider.ExistsAsync(result.StoragePath!));
    }

    [Fact]
    public async Task Exists_IsFalseAfterDelete()
    {
        var provider = CreateProvider();
        var result = await provider.UploadAsync(Content("x"), "a.txt", "text/plain");
        Assert.True(await provider.ExistsAsync(result.StoragePath!));

        await provider.DeleteAsync(result.StoragePath!);

        Assert.False(await provider.ExistsAsync(result.StoragePath!));
    }

    [Fact]
    public async Task Delete_OfMissingFile_DoesNotThrow()
    {
        var provider = CreateProvider();

        await provider.DeleteAsync("2000/01/01/00000000000000000000000000000000_missing.txt");
    }

    [Fact]
    public async Task Download_OfMissingFile_ThrowsFileNotFound()
    {
        var provider = CreateProvider();

        await Assert.ThrowsAsync<FileNotFoundException>(
            () => provider.DownloadAsync("2000/01/01/00000000000000000000000000000000_missing.txt"));
    }

    [Fact]
    public async Task GetUrl_ReturnsAValue()
    {
        var provider = CreateProvider();
        var result = await provider.UploadAsync(Content("x"), "a.txt", "text/plain");

        var url = await provider.GetUrlAsync(result.StoragePath!, TimeSpan.FromMinutes(1));

        Assert.False(string.IsNullOrWhiteSpace(url));
    }
}
