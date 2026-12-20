using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tenvora.Api.Common;
using Tenvora.Api.Services;

namespace Tenvora.Api.Controllers;

[ApiController, Route("api/media"), Authorize]
public sealed class MediaController(IObjectStorageService storage) : ControllerBase
{
    public sealed record UploadMediaRequest(string? DataUrl, string? Folder, string? FileName);

    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpPost("upload")]
    [Authorize(Roles = "TenantAdmin,OperationsManager")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadForm([FromForm] IFormFile file, [FromForm] string? folder)
    {
        if (file == null || file.Length == 0)
            return BadRequest(ApiResult.Fail("No file provided."));

        if (file.Length > ObjectStorageService.MaxUploadBytes)
            return BadRequest(ApiResult.Fail("File exceeds 15MB limit."));

        var tenantId = User.GetTenantId();
        var cleanSubFolder = SanitizeSubFolder(folder);
        var targetFolder = $"tenvora/{tenantId:D}/{cleanSubFolder}";

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await storage.UploadAsync(stream, file.FileName, file.ContentType, targetFolder);

            if (string.IsNullOrEmpty(result.Url))
                return StatusCode(500, ApiResult.Fail("Could not upload file to storage."));

            return Ok(ApiResult<StorageUploadResult>.Ok(result));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or FormatException)
        {
            return BadRequest(ApiResult.Fail(ex.Message));
        }
    }

    [HttpPost("upload-dataurl")]
    [Authorize(Roles = "TenantAdmin,OperationsManager")]
    public async Task<IActionResult> UploadDataUrl([FromBody] UploadMediaRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.DataUrl))
            return BadRequest(ApiResult.Fail("No image data provided."));

        var tenantId = User.GetTenantId();
        var cleanSubFolder = SanitizeSubFolder(request.Folder);
        var targetFolder = $"tenvora/{tenantId:D}/{cleanSubFolder}";

        try
        {
            var result = await storage.UploadDataUrlAsync(request.DataUrl, targetFolder, request.FileName);

            if (string.IsNullOrEmpty(result.Url))
                return StatusCode(500, ApiResult.Fail("Could not upload image to storage."));

            return Ok(ApiResult<StorageUploadResult>.Ok(result));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or FormatException)
        {
            return BadRequest(ApiResult.Fail(ex.Message));
        }
    }

    [HttpGet("files/{tenantId:guid}/{folder}/{fileName}")]
    [Authorize]
    public IActionResult GetFile(Guid tenantId, string folder, string fileName)
    {
        var callerTenantId = User.GetTenantId();
        if (callerTenantId == Guid.Empty || callerTenantId != tenantId)
            return Forbid();

        if (!storage.TryGetLocalFile(tenantId, folder, fileName, out var fullPath, out var contentType))
            return NotFound();

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, max-age=3600";

        if (string.Equals(contentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            return PhysicalFile(fullPath, contentType, Path.GetFileName(fullPath));
        }

        return PhysicalFile(fullPath, contentType);
    }

    private static string SanitizeSubFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "uploads";
        var cleaned = Regex.Replace(folder.Trim(), @"[^a-zA-Z0-9_\-]+", "_").Trim('_');
        return string.IsNullOrWhiteSpace(cleaned) ? "uploads" : cleaned;
    }
}
