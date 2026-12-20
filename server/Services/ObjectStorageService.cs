using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Tenvora.Api.Services;

public sealed class ObjectStorageService : IObjectStorageService
{
    public const int MaxUploadBytes = 15_000_000;
    private const int MaxBase64Chars = ((MaxUploadBytes + 2) / 3) * 4;

    private static readonly Dictionary<string, (string MimeType, string Extension)> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jpg"] = ("image/jpeg", "jpg"),
        ["jpeg"] = ("image/jpeg", "jpg"),
        ["png"] = ("image/png", "png"),
        ["webp"] = ("image/webp", "webp"),
        ["pdf"] = ("application/pdf", "pdf")
    };

    private static readonly Dictionary<string, (string MimeType, string Extension)> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ("image/jpeg", "jpg"),
        ["image/jpg"] = ("image/jpeg", "jpg"),
        ["image/png"] = ("image/png", "png"),
        ["image/webp"] = ("image/webp", "webp"),
        ["application/pdf"] = ("application/pdf", "pdf")
    };

    private static readonly Regex SafeSegmentRegex = new(@"^[a-zA-Z0-9_\-\.]+$", RegexOptions.Compiled);

    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<ObjectStorageService> _logger;
    private readonly IHttpClientFactory? _httpClientFactory;
    private readonly string _localStorageRoot;

    public bool IsCloudStorage => !string.IsNullOrWhiteSpace(GetSupabaseUrl()) && !string.IsNullOrWhiteSpace(GetSupabaseKey());

    public ObjectStorageService(
        IWebHostEnvironment env,
        IConfiguration config,
        ILogger<ObjectStorageService> logger,
        IHttpClientFactory? httpClientFactory = null)
    {
        _env = env;
        _config = config;
        _logger = logger;
        _httpClientFactory = httpClientFactory;

        _localStorageRoot = Path.Combine(_env.ContentRootPath, "App_Data", "uploads");
        if (!Directory.Exists(_localStorageRoot))
        {
            try
            {
                Directory.CreateDirectory(_localStorageRoot);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not initialize local media directory at {StorageRoot}", _localStorageRoot);
            }
        }
    }

    private string? GetSupabaseUrl() =>
        (_config["SUPABASE_STORAGE_URL"]
         ?? Environment.GetEnvironmentVariable("SUPABASE_STORAGE_URL")
         ?? _config["SUPABASE_URL"]
         ?? Environment.GetEnvironmentVariable("SUPABASE_URL"))?.Trim().TrimEnd('/');

    private string? GetSupabaseKey() =>
        (_config["SUPABASE_SERVICE_ROLE_KEY"]
         ?? Environment.GetEnvironmentVariable("SUPABASE_SERVICE_ROLE_KEY")
         ?? _config["SUPABASE_SERVICE_KEY"]
         ?? Environment.GetEnvironmentVariable("SUPABASE_SERVICE_KEY")
         ?? _config["SUPABASE_ANON_KEY"]
         ?? Environment.GetEnvironmentVariable("SUPABASE_ANON_KEY"))?.Trim();

    private string GetSupabaseBucket() =>
        (_config["SUPABASE_STORAGE_BUCKET"]
         ?? Environment.GetEnvironmentVariable("SUPABASE_STORAGE_BUCKET")
         ?? "uploads").Trim();

    private bool IsSupabaseStoragePublic() =>
        string.Equals(
            _config["SUPABASE_STORAGE_PUBLIC"] ?? Environment.GetEnvironmentVariable("SUPABASE_STORAGE_PUBLIC"),
            "true",
            StringComparison.OrdinalIgnoreCase);

    public async Task<StorageUploadResult> UploadAsync(
        Stream stream,
        string fileName,
        string contentType,
        string folder,
        CancellationToken ct = default)
    {
        if (stream == null || (stream.CanSeek && stream.Length == 0))
            throw new ArgumentException("Stream cannot be empty.", nameof(stream));

        if (stream.CanSeek && stream.Length > MaxUploadBytes)
            throw new InvalidOperationException("File exceeds maximum allowed size of 15MB.");

        if (stream.CanSeek) stream.Position = 0;

        byte[] bytes;
        using (var ms = new MemoryStream())
        {
            var buffer = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                totalRead += read;
                if (totalRead > MaxUploadBytes)
                    throw new InvalidOperationException("File exceeds maximum allowed size of 15MB.");
                ms.Write(buffer, 0, read);
            }

            if (totalRead == 0)
                throw new ArgumentException("Stream cannot be empty.", nameof(stream));

            bytes = ms.ToArray();
        }

        var (verifiedMimeType, verifiedExt) = ValidateAndResolveMediaType(fileName, contentType, bytes);

        var hashBytes = SHA256.HashData(bytes);
        var fileHash = Convert.ToHexString(hashBytes).ToLowerInvariant();

        var safeFolderName = SanitizeFolder(folder);
        var rawName = Path.GetFileNameWithoutExtension(fileName ?? string.Empty);
        var cleanName = Regex.Replace(rawName, @"[^a-zA-Z0-9_\-]+", "_").Trim('_');
        if (string.IsNullOrWhiteSpace(cleanName)) cleanName = "document";
        if (cleanName.Length > 64) cleanName = cleanName[..64];
        var uniqueFileName = $"{fileHash[..12]}_{cleanName}.{verifiedExt}";

        // 1. Upload to Supabase Storage when configured
        var supabaseUrl = GetSupabaseUrl();
        var supabaseKey = GetSupabaseKey();
        if (!string.IsNullOrWhiteSpace(supabaseUrl) && !string.IsNullOrWhiteSpace(supabaseKey))
        {
            var bucket = GetSupabaseBucket();
            var objectPath = $"{safeFolderName}/{uniqueFileName}";
            var uploadEndpoint = $"{supabaseUrl}/storage/v1/object/{Uri.EscapeDataString(bucket)}/{objectPath}";
            try
            {
                using var client = _httpClientFactory?.CreateClient() ?? new HttpClient();
                using var req = new HttpRequestMessage(HttpMethod.Post, uploadEndpoint);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supabaseKey);
                req.Headers.TryAddWithoutValidation("apikey", supabaseKey);
                req.Headers.TryAddWithoutValidation("x-upsert", "true");
                var content = new ByteArrayContent(bytes);
                content.Headers.ContentType = new MediaTypeHeaderValue(verifiedMimeType);
                req.Content = content;

                using var resp = await client.SendAsync(req, ct);
                if (resp.IsSuccessStatusCode)
                {
                    if (IsSupabaseStoragePublic())
                    {
                        var publicUrl = $"{supabaseUrl}/storage/v1/object/public/{Uri.EscapeDataString(bucket)}/{objectPath}";
                        return new StorageUploadResult(publicUrl, publicUrl, fileHash, verifiedMimeType, bytes.Length);
                    }

                    var signedUrl = await TryCreateSupabaseSignedUrlAsync(client, supabaseUrl, supabaseKey, bucket, objectPath, ct);
                    if (!string.IsNullOrWhiteSpace(signedUrl))
                    {
                        return new StorageUploadResult(signedUrl, signedUrl, fileHash, verifiedMimeType, bytes.Length);
                    }

                    _logger.LogWarning("Supabase Storage signed URL generation failed; falling back to authenticated local storage.");
                }
                else
                {
                    _logger.LogWarning("Supabase Storage upload returned {StatusCode}; falling back to local storage.", resp.StatusCode);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Supabase Storage upload failed; falling back to local storage.");
            }
        }

        // 2. Local disk storage outside wwwroot, served only through authenticated MediaController
        var (storageRelativeDir, apiRelativeUrl) = ResolveLocalPaths(safeFolderName, uniqueFileName);
        var targetDir = Path.Combine(_localStorageRoot, storageRelativeDir);
        Directory.CreateDirectory(targetDir);

        var filePath = Path.Combine(targetDir, uniqueFileName);
        await File.WriteAllBytesAsync(filePath, bytes, ct);

        return new StorageUploadResult(apiRelativeUrl, apiRelativeUrl, fileHash, verifiedMimeType, bytes.Length);
    }

    public async Task<StorageUploadResult> UploadDataUrlAsync(
        string dataUrl,
        string folder,
        string? fileName = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dataUrl))
            throw new ArgumentException("Data URL cannot be empty.", nameof(dataUrl));

        var trimmed = dataUrl.Trim();

        // Already a hosted URL
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return new StorageUploadResult(trimmed, trimmed, "", "application/octet-stream", 0);
        }

        if (trimmed.StartsWith("/api/media/files/", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            ValidateLocalUrlMatchesFolderTenant(trimmed, folder);
            return new StorageUploadResult(trimmed, trimmed, "", "application/octet-stream", 0);
        }

        var commaIdx = trimmed.IndexOf(',');
        if (commaIdx < 0)
            throw new ArgumentException("Invalid data URL format.", nameof(dataUrl));

        var header = trimmed[..commaIdx].Trim().ToLowerInvariant();
        if (!header.StartsWith("data:", StringComparison.Ordinal) || !header.Contains(";base64", StringComparison.Ordinal))
            throw new ArgumentException("Data URL must use base64 encoding.", nameof(dataUrl));

        var declaredMime = header["data:".Length..].Split(';', 2)[0].Trim();
        if (!AllowedContentTypes.TryGetValue(declaredMime, out var allowedType))
            throw new ArgumentException($"Unsupported file type '{declaredMime}'. Allowed types: JPEG, PNG, WebP, PDF.", nameof(dataUrl));

        var base64Data = trimmed[(commaIdx + 1)..].Trim();
        if (base64Data.Length == 0)
            throw new ArgumentException("Data URL payload cannot be empty.", nameof(dataUrl));

        // Reject oversized payloads before allocating decoded bytes
        var estimatedDecodedBytes = EstimateBase64DecodedBytes(base64Data);
        if (base64Data.Length > MaxBase64Chars + 4096 || estimatedDecodedBytes > MaxUploadBytes)
            throw new InvalidOperationException("File exceeds maximum allowed size of 15MB.");

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64Data);
        }
        catch (FormatException)
        {
            throw new ArgumentException("Invalid base64 image payload.", nameof(dataUrl));
        }

        var actualFileName = string.IsNullOrWhiteSpace(fileName)
            ? $"capture_{Guid.NewGuid():N}.{allowedType.Extension}"
            : (fileName.Contains('.') ? fileName : $"{fileName}.{allowedType.Extension}");

        using var stream = new MemoryStream(bytes);
        return await UploadAsync(stream, actualFileName, allowedType.MimeType, folder, ct);
    }

    public bool TryGetLocalFile(
        Guid tenantId,
        string folder,
        string fileName,
        out string fullPath,
        out string contentType)
    {
        fullPath = string.Empty;
        contentType = string.Empty;

        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(fileName))
            return false;

        if (!IsSafePathSegment(folder) || !IsSafePathSegment(fileName))
            return false;

        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        if (!AllowedExtensions.TryGetValue(ext, out var allowed))
            return false;

        var rootFull = Path.GetFullPath(_localStorageRoot);
        var candidatePath = Path.GetFullPath(Path.Combine(rootFull, tenantId.ToString("D"), folder, fileName));
        var expectedPrefix = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;

        if (!candidatePath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!File.Exists(candidatePath))
            return false;

        fullPath = candidatePath;
        contentType = allowed.MimeType;
        return true;
    }

    private static (string MimeType, string Extension) ValidateAndResolveMediaType(
        string? fileName,
        string? contentType,
        byte[] bytes)
    {
        var ext = Path.GetExtension(fileName ?? string.Empty).TrimStart('.').ToLowerInvariant();
        (string MimeType, string Extension)? extInfo = null;
        if (!string.IsNullOrWhiteSpace(ext))
        {
            if (!AllowedExtensions.TryGetValue(ext, out var resolvedExt))
                throw new ArgumentException($"Unsupported file extension '.{ext}'. Allowed types: jpg, jpeg, png, webp, pdf.");
            extInfo = resolvedExt;
        }

        (string MimeType, string Extension)? ctInfo = null;
        var cleanContentType = contentType?.Split(';', 2)[0].Trim();
        if (!string.IsNullOrWhiteSpace(cleanContentType))
        {
            if (!AllowedContentTypes.TryGetValue(cleanContentType, out var resolvedCt))
                throw new ArgumentException($"Unsupported content type '{cleanContentType}'. Allowed types: JPEG, PNG, WebP, PDF.");
            ctInfo = resolvedCt;
        }

        if (extInfo.HasValue && ctInfo.HasValue && !string.Equals(extInfo.Value.MimeType, ctInfo.Value.MimeType, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("File extension does not match declared content type.");

        var detected = DetectMagicBytes(bytes)
            ?? throw new ArgumentException("File content does not match an allowed image (JPEG, PNG, WebP) or PDF signature.");

        if (extInfo.HasValue && !string.Equals(detected.MimeType, extInfo.Value.MimeType, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("File content does not match its file extension.");

        if (ctInfo.HasValue && !string.Equals(detected.MimeType, ctInfo.Value.MimeType, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("File content does not match its declared content type.");

        return detected;
    }

    private static (string MimeType, string Extension)? DetectMagicBytes(byte[] bytes)
    {
        if (bytes.Length >= 3 &&
            bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return ("image/jpeg", "jpg");
        }

        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return ("image/png", "png");
        }

        if (bytes.Length >= 12 &&
            bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
        {
            return ("image/webp", "webp");
        }

        if (bytes.Length >= 5 &&
            bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46 && bytes[4] == 0x2D)
        {
            return ("application/pdf", "pdf");
        }

        return null;
    }

    private static long EstimateBase64DecodedBytes(string base64)
    {
        var nonWhitespaceLen = 0;
        var padding = 0;
        for (int i = 0; i < base64.Length; i++)
        {
            var ch = base64[i];
            if (char.IsWhiteSpace(ch)) continue;
            nonWhitespaceLen++;
            if (ch == '=') padding++;
        }

        return ((long)nonWhitespaceLen / 4) * 3 - Math.Min(padding, 2);
    }

    private static (string StorageRelativeDir, string ApiRelativeUrl) ResolveLocalPaths(string safeFolderName, string uniqueFileName)
    {
        var segments = safeFolderName.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length >= 2 &&
            string.Equals(segments[0], "tenvora", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(segments[1], out var tenantId))
        {
            var subFolder = segments.Length >= 3 ? segments[2] : "uploads";
            if (!IsSafePathSegment(subFolder)) subFolder = "uploads";
            var tenantStr = tenantId.ToString("D");
            return (Path.Combine(tenantStr, subFolder), $"/api/media/files/{tenantStr}/{subFolder}/{uniqueFileName}");
        }

        var fallbackFolder = segments.Length > 0 && IsSafePathSegment(segments[0]) ? segments[0] : "uploads";
        return (fallbackFolder, $"/api/media/files/{fallbackFolder}/{uniqueFileName}");
    }

    private static void ValidateLocalUrlMatchesFolderTenant(string url, string folder)
    {
        var safeFolder = SanitizeFolder(folder);
        var segments = safeFolder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || !string.Equals(segments[0], "tenvora", StringComparison.OrdinalIgnoreCase) || !Guid.TryParse(segments[1], out var tenantId))
            return;

        var tenantStr = tenantId.ToString("D");
        var validApiPrefix = $"/api/media/files/{tenantStr}/";
        var validLegacyPrefix = $"/uploads/tenvora/{tenantStr}/";
        if (!url.StartsWith(validApiPrefix, StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith(validLegacyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Image path does not belong to this workspace.");
        }
    }

    private async Task<string?> TryCreateSupabaseSignedUrlAsync(
        HttpClient client,
        string supabaseUrl,
        string supabaseKey,
        string bucket,
        string objectPath,
        CancellationToken ct)
    {
        var signEndpoint = $"{supabaseUrl}/storage/v1/object/sign/{Uri.EscapeDataString(bucket)}/{objectPath}";
        using var signReq = new HttpRequestMessage(HttpMethod.Post, signEndpoint);
        signReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supabaseKey);
        signReq.Headers.TryAddWithoutValidation("apikey", supabaseKey);
        signReq.Content = new StringContent("{\"expiresIn\":3600}", System.Text.Encoding.UTF8, "application/json");

        using var signResp = await client.SendAsync(signReq, ct);
        if (!signResp.IsSuccessStatusCode) return null;

        var json = await signResp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("signedURL", out var signedEl) && signedEl.ValueKind == JsonValueKind.String)
        {
            var signedPath = signedEl.GetString();
            if (!string.IsNullOrWhiteSpace(signedPath))
            {
                return signedPath.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? signedPath
                    : $"{supabaseUrl}/storage/v1{signedPath}";
            }
        }

        return null;
    }

    private static bool IsSafePathSegment(string segment) =>
        !string.IsNullOrWhiteSpace(segment)
        && segment != "."
        && segment != ".."
        && !segment.Contains("..", StringComparison.Ordinal)
        && !segment.Contains('/', StringComparison.Ordinal)
        && !segment.Contains('\\', StringComparison.Ordinal)
        && SafeSegmentRegex.IsMatch(segment);

    private static string SanitizeFolder(string folder)
    {
        var cleaned = Regex.Replace(folder ?? string.Empty, @"[^a-zA-Z0-9_\-\/]+", "_").Trim('/');
        cleaned = cleaned.Replace("..", "_", StringComparison.Ordinal);
        return string.IsNullOrWhiteSpace(cleaned) ? "receipts" : cleaned;
    }
}
