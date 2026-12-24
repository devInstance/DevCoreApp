#nullable enable

using DevInstance.DevCoreApp.Server.Api.Core.Controllers;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Files;
using DevInstance.DevCoreApp.Server.Services.Core.Settings;
using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using SkiaSharp;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Files;

public sealed class FileServiceTests : IDisposable
{
    private static readonly Guid OrgA = Guid.NewGuid();
    private static readonly Guid OrgB = Guid.NewGuid();

    private readonly TestOperationContext operation = new();
    private readonly MemoryCache cache = new(new MemoryCacheOptions());
    private readonly FileService service;
    private byte[] stored = [];

    public FileServiceTests()
    {
        operation.ScopeTo(OrgA);
        var storage = new Mock<IFileStorageProvider>();
        storage.Setup(s => s.Name).Returns("Test");
        storage.Setup(s => s.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new FileUploadResult { Success = true, StoragePath = "a/b", SizeBytes = stored.Length });
        storage.Setup(s => s.DownloadAsync("a/b", It.IsAny<CancellationToken>())).ReturnsAsync(() => new MemoryStream(stored));
        var auth = new Mock<IAuthorizationContext>();
        auth.Setup(a => a.CurrentProfile).Returns(new UserProfile { Id = Guid.NewGuid() });

        service = new FileService(new IScopeManagerMock(), TimerProviderMock.CreateTimerProvider(),
            new TestRepositoryFactory(TestRepositoryFactory.NewDatabase(), operation), auth.Object,
            storage.Object, new Mock<ISettingsService>().Object, operation, cache);
    }

    public void Dispose() => cache.Dispose();

    private async Task<string> UploadAsync(byte[] content, string contentType)
    {
        stored = content;
        return (await service.UploadAsync(new MemoryStream(content), "file", contentType, "Invoice", "42")).Result!.Id;
    }

    private static byte[] Png(int width, int height, SKColorType type = SKColorType.Rgba8888)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, type, SKAlphaType.Opaque));
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public async Task A_thumbnail_fits_the_requested_size()
    {
        var id = await UploadAsync(Png(300, 200), "image/png");

        using var thumbnail = SKBitmap.Decode((await service.GetThumbnailAsync(id, 100)).Result);

        Assert.Equal((100, 67), (thumbnail.Width, thumbnail.Height));
    }

    [Theory]
    [InlineData("application/pdf")]
    [InlineData("image/svg+xml")]
    [InlineData("image/png")] // says it is an image, but is not
    public async Task What_is_not_a_readable_image_has_no_thumbnail(string contentType)
    {
        var id = await UploadAsync(Encoding.UTF8.GetBytes("not an image"), contentType);
        Assert.Null((await service.GetThumbnailAsync(id)).Result);
    }

    [Fact]
    public void An_image_with_too_many_pixels_is_not_decoded()
        => Assert.Null(ImageResizer.ResizeToPng(Png(7200, 7000, SKColorType.Gray8), 100, 100));

    [Fact]
    public async Task Another_organization_cannot_see_the_file_even_when_the_thumbnail_is_cached()
    {
        var id = await UploadAsync(Png(20, 20), "image/png");
        Assert.NotNull((await service.GetThumbnailAsync(id)).Result);
        Assert.Single((await service.GetByEntityAsync("Invoice", "42")).Result!.Items);

        operation.ScopeTo(OrgB);

        await Assert.ThrowsAsync<RecordNotFoundException>(() => service.GetThumbnailAsync(id));
        await Assert.ThrowsAsync<RecordNotFoundException>(() => service.DownloadAsync(id));
        Assert.Empty((await service.GetByEntityAsync("Invoice", "42")).Result!.Items);
    }

    [Theory]
    [InlineData("image/png", true)]
    [InlineData("text/html", false)]
    [InlineData("image/svg+xml", false)]
    public async Task Only_raster_images_are_shown_inline(string contentType, bool inline)
    {
        var id = await UploadAsync([1], contentType);
        var controller = new FileController(service) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

        var file = Assert.IsAssignableFrom<FileResult>(await controller.GetContentAsync(id));

        Assert.Equal(inline, string.IsNullOrEmpty(file.FileDownloadName)); // a download name means "attachment"
        Assert.Equal("nosniff", controller.Response.Headers.XContentTypeOptions);
    }
}
