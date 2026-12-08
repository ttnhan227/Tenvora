using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Tenvora.Api.Common;

public class ApiResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<string> Errors { get; set; } = [];
    public string? Code { get; set; }

    [JsonIgnore]
    public int? StatusCode { get; set; }

    [JsonIgnore]
    public string? ErrorCode
    {
        get => Code;
        set => Code = value;
    }

    public static ApiResult Ok(string? message = null) =>
        new() { Success = true, Message = message ?? "Success" };

    public static ApiResult Fail(string error, string? code = null, int? statusCode = null) =>
        new() { Success = false, Message = error, Errors = [error], Code = code ?? "request_invalid", StatusCode = statusCode };

    public static ApiResult Fail(List<string> errors, string? code = null, int? statusCode = null) =>
        new() { Success = false, Message = errors.FirstOrDefault() ?? "Operation failed", Errors = errors, Code = code ?? "request_invalid", StatusCode = statusCode };

    public static ApiResult Validation(string error, string? code = null) =>
        Fail(error, code ?? "request_invalid", StatusCodes.Status400BadRequest);

    public static ApiResult NotFound(string error, string? code = null) =>
        Fail(error, code ?? "not_found", StatusCodes.Status404NotFound);

    public static ApiResult Conflict(string error, string? code = null) =>
        Fail(error, code ?? "state_conflict", StatusCodes.Status409Conflict);

    public static ApiResult Forbidden(string error, string? code = null) =>
        Fail(error, code ?? "forbidden", StatusCodes.Status403Forbidden);

    public static ApiResult Unauthorized(string error, string? code = null) =>
        Fail(error, code ?? "unauthorized", StatusCodes.Status401Unauthorized);

    public static ApiResult ServiceUnavailable(string error, string? code = null) =>
        Fail(error, code ?? "service_unavailable", StatusCodes.Status503ServiceUnavailable);
}

public class ApiResult<T> : ApiResult
{
    public T? Data { get; set; }

    public static ApiResult<T> Ok(T data, string? message = null) =>
        new() { Success = true, Data = data, Message = message ?? "Success" };

    public new static ApiResult<T> Fail(string error, string? code = null, int? statusCode = null) =>
        new() { Success = false, Message = error, Errors = [error], Code = code ?? "request_invalid", StatusCode = statusCode };

    public new static ApiResult<T> Fail(List<string> errors, string? code = null, int? statusCode = null) =>
        new() { Success = false, Message = errors.FirstOrDefault() ?? "Operation failed", Errors = errors, Code = code ?? "request_invalid", StatusCode = statusCode };

    public new static ApiResult<T> Validation(string error, string? code = null) =>
        Fail(error, code ?? "request_invalid", StatusCodes.Status400BadRequest);

    public new static ApiResult<T> NotFound(string error, string? code = null) =>
        Fail(error, code ?? "not_found", StatusCodes.Status404NotFound);

    public new static ApiResult<T> Conflict(string error, string? code = null) =>
        Fail(error, code ?? "state_conflict", StatusCodes.Status409Conflict);

    public new static ApiResult<T> Forbidden(string error, string? code = null) =>
        Fail(error, code ?? "forbidden", StatusCodes.Status403Forbidden);

    public new static ApiResult<T> Unauthorized(string error, string? code = null) =>
        Fail(error, code ?? "unauthorized", StatusCodes.Status401Unauthorized);

    public new static ApiResult<T> ServiceUnavailable(string error, string? code = null) =>
        Fail(error, code ?? "service_unavailable", StatusCodes.Status503ServiceUnavailable);
}

public static class ApiResultExtensions
{
    private static readonly HashSet<string> NotFoundCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "not_found",
        "resource_not_found"
    };

    private static readonly HashSet<string> ConflictCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "state_conflict",
        "duplicate_record",
        "concurrency_conflict",
        "idempotency_conflict",
        "duplicate_sku",
        "duplicate_email",
        "duplicate_company_name"
    };

    public static IActionResult ToActionResult(this ApiResult result) => MapActionResult(result);

    public static IActionResult ToActionResult<T>(this ApiResult<T> result) => MapActionResult(result);

    private static IActionResult MapActionResult(ApiResult result)
    {
        if (result.Success) return new OkObjectResult(result);

        var statusCode = result.StatusCode ?? InferStatusCodeFromCode(result.Code);

        return statusCode switch
        {
            StatusCodes.Status404NotFound => new NotFoundObjectResult(result),
            StatusCodes.Status409Conflict => new ConflictObjectResult(result),
            StatusCodes.Status401Unauthorized => new UnauthorizedObjectResult(result),
            StatusCodes.Status400BadRequest => new BadRequestObjectResult(result),
            _ => new ObjectResult(result) { StatusCode = statusCode }
        };
    }

    private static int InferStatusCodeFromCode(string? code)
    {
        if (!string.IsNullOrEmpty(code))
        {
            if (NotFoundCodes.Contains(code)) return StatusCodes.Status404NotFound;
            if (ConflictCodes.Contains(code)) return StatusCodes.Status409Conflict;
        }
        return StatusCodes.Status400BadRequest;
    }
}
