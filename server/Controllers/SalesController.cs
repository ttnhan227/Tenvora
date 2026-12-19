using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Tenvora.Api.Common;
using Tenvora.Api.Dtos;
using Tenvora.Api.Services;

namespace Tenvora.Api.Controllers;

[ApiController, Route("api/sales"), Authorize]
public sealed class SalesController(IBusinessService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? search, [FromQuery] Guid? customerId,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? page = null, [FromQuery] int? pageSize = null,
        [FromQuery] string? status = null, [FromQuery] string? paymentStatus = null)
    {
        if (page.HasValue)
        {
            return (await service.GetSalesPagedAsync(User.GetTenantId(), search, customerId, from, to, page.Value, pageSize ?? 20, status, paymentStatus)).ToActionResult();
        }
        return (await service.GetSalesAsync(User.GetTenantId(), search, customerId, from, to, status, paymentStatus)).ToActionResult();
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id) =>
        (await service.GetSaleAsync(User.GetTenantId(), id)).ToActionResult();

    [HttpPost, Authorize(Roles = "TenantAdmin,OperationsManager"), EnableRateLimiting("payments-rate-limit")]
    public async Task<IActionResult> Create([FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CreateSaleRequest request) =>
        (await service.CreateSaleAsync(User.GetTenantId(), idempotencyKey?.Trim() ?? string.Empty, request)).ToActionResult();

    [HttpPost("{id:guid}/payments"), Authorize(Roles = "TenantAdmin,OperationsManager"), EnableRateLimiting("payments-rate-limit")]
    public async Task<IActionResult> RecordPayment(Guid id, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        RecordBusinessPaymentRequest request) =>
        (await service.RecordPaymentAsync(User.GetTenantId(), id, idempotencyKey?.Trim() ?? string.Empty, request)).ToActionResult();

    [HttpPost("{id:guid}/payments/{paymentId:guid}/reverse"), Authorize(Roles = "TenantAdmin,OperationsManager"), EnableRateLimiting("payments-rate-limit")]
    public async Task<IActionResult> ReversePayment(Guid id, Guid paymentId, [FromBody] ReversePaymentRequest request)
    {
        var userId = User.GetUserId();
        return (await service.ReverseSalePaymentAsync(User.GetTenantId(), id, paymentId, userId == Guid.Empty ? null : userId, request)).ToActionResult();
    }

    [HttpPost("{id:guid}/void"), Authorize(Roles = "TenantAdmin,OperationsManager"), EnableRateLimiting("payments-rate-limit")]
    public async Task<IActionResult> Void(Guid id, [FromBody] VoidSaleRequest? request = null)
    {
        var userId = User.GetUserId();
        return (await service.VoidSaleAsync(User.GetTenantId(), id, userId == Guid.Empty ? null : userId, request)).ToActionResult();
    }

    [HttpPost("{id:guid}/correct"), Authorize(Roles = "TenantAdmin,OperationsManager"), EnableRateLimiting("payments-rate-limit")]
    public async Task<IActionResult> Correct(
        Guid id,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] CorrectSaleRequest request)
    {
        var userId = User.GetUserId();
        return (await service.CorrectSaleAsync(
            User.GetTenantId(), id, userId == Guid.Empty ? null : userId, idempotencyKey?.Trim() ?? string.Empty, request)).ToActionResult();
    }

    [HttpPost("{id:guid}/returns"), Authorize(Roles = "TenantAdmin,OperationsManager"), EnableRateLimiting("payments-rate-limit")]
    public async Task<IActionResult> CreateReturn(
        Guid id,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] CreateSaleReturnRequest request)
    {
        var userId = User.GetUserId();
        return (await service.CreateSaleReturnAsync(
            User.GetTenantId(), id, userId == Guid.Empty ? null : userId, idempotencyKey?.Trim() ?? string.Empty, request)).ToActionResult();
    }
}
