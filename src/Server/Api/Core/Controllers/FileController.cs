using DevInstance.DevCoreApp.Server.Services.Core.Files;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.Files;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

[Route("api/files")]
[Authorize]
public class FileController : ApiControllerBase
{
    private readonly IFileService _fileService;

    public FileController(IFileService fileService)
    {
        _fileService = fileService;
    }

    [HttpPost("upload")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<FileRecordItem>> UploadAsync(
        IFormFile file,
        [FromForm] string? entityType = null,
        [FromForm] string? entityId = null)
    {
        // IFormFile is an HTTP type services must not see; the stream stays open for the call.
        await using var stream = file.OpenReadStream();
        return await HandleServiceAsync(() => _fileService.UploadAsync(
            stream, file.FileName, file.ContentType, entityType, entityId));
    }

    [HttpGet("{filePublicId}/download")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DownloadAsync(string filePublicId)
    {
        // Unwrap: a failed result maps to its status (404, 403, …) instead of a null dereference → 500.
        var download = Unwrap(await _fileService.DownloadAsync(filePublicId));
        return File(download.Stream, download.ContentType, download.FileName);
    }

    /// <summary>
    /// For an <c>&lt;img&gt;</c> source: images are shown inline. Anything else comes as a download, because an
    /// uploaded HTML or SVG file would run its scripts on this application's own origin.
    /// </summary>
    [HttpGet("{filePublicId}/content")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetContentAsync(string filePublicId)
    {
        var download = Unwrap(await _fileService.DownloadAsync(filePublicId));
        Response.Headers.XContentTypeOptions = "nosniff";
        return FileRecordItem.IsRasterImage(download.ContentType)
            ? File(download.Stream, download.ContentType)
            : File(download.Stream, download.ContentType, download.FileName);
    }

    /// <summary>A PNG thumbnail, or 404 when the file is not an image that can be resized.</summary>
    [HttpGet("{filePublicId}/thumbnail")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetThumbnailAsync(string filePublicId, [FromQuery] int size = 160)
    {
        var thumbnail = Unwrap(await _fileService.GetThumbnailAsync(filePublicId, size));
        if (thumbnail == null)
            return NotFound();

        Response.Headers.CacheControl = "private, max-age=3600";
        return File(thumbnail, "image/png");
    }

    [HttpGet("entity/{entityType}/{entityId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public Task<ActionResult<PagedList<FileRecordItem>>> GetByEntityAsync(string entityType, string entityId)
        => HandleServiceAsync(() => _fileService.GetByEntityAsync(entityType, entityId));

    [HttpDelete("{filePublicId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public Task<ActionResult<bool>> DeleteAsync(string filePublicId)
    {
        return HandleServiceAsync(() => _fileService.DeleteAsync(filePublicId));
    }

    [HttpGet("{filePublicId}/url")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public Task<ActionResult<string>> GetUrlAsync(string filePublicId, [FromQuery] int? expiryMinutes = null)
    {
        // Minutes -> TimeSpan: TimeSpan has no stable query-string form, so the API takes minutes.
        TimeSpan? expiry = expiryMinutes.HasValue ? TimeSpan.FromMinutes(expiryMinutes.Value) : null;
        return HandleServiceAsync(() => _fileService.GetUrlAsync(filePublicId, expiry));
    }
}
