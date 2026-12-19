using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Tenvora.Api.Common;
using Tenvora.Api.Dtos;
using Tenvora.Api.Services;

namespace Tenvora.Api.Controllers;

[ApiController, Route("api/products"), Authorize]
public sealed class ProductsController(IBusinessService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? search, [FromQuery] bool? active = true,
        [FromQuery] int? page = null, [FromQuery] int? pageSize = null, [FromQuery] string? stock = null, [FromQuery] string? category = null)
    {
        if (page.HasValue)
        {
            return (await service.GetProductsPagedAsync(User.GetTenantId(), search, active, page.Value, pageSize ?? 20, stock, category)).ToActionResult();
        }
        return (await service.GetProductsAsync(User.GetTenantId(), search, active, stock, category)).ToActionResult();
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id) =>
        (await service.GetProductAsync(User.GetTenantId(), id)).ToActionResult();

    [HttpPost, Authorize(Roles = "TenantAdmin,OperationsManager")]
    public async Task<IActionResult> Create(CreateProductRequest request) =>
        (await service.CreateProductAsync(User.GetTenantId(), request)).ToActionResult();

    [HttpPut("{id:guid}"), Authorize(Roles = "TenantAdmin,OperationsManager")]
    public async Task<IActionResult> Update(Guid id, UpdateProductRequest request) =>
        (await service.UpdateProductAsync(User.GetTenantId(), id, request)).ToActionResult();

    [HttpDelete("{id:guid}"), Authorize(Roles = "TenantAdmin,OperationsManager")]
    public async Task<IActionResult> Delete(Guid id) =>
        (await service.DeleteProductAsync(User.GetTenantId(), id)).ToActionResult();

    [HttpGet("units")]
    public async Task<IActionResult> GetUnits() =>
        (await service.GetDistinctProductUnitsAsync(User.GetTenantId())).ToActionResult();

    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories() =>
        (await service.GetDistinctProductCategoriesAsync(User.GetTenantId())).ToActionResult();

    [HttpGet("adjustments")]
    public async Task<IActionResult> GetAdjustments([FromQuery] Guid? productId) =>
        (await service.GetStockAdjustmentsAsync(User.GetTenantId(), productId)).ToActionResult();

    [HttpPost("adjustments"), Authorize(Roles = "TenantAdmin,OperationsManager"), EnableRateLimiting("payments-rate-limit")]
    public async Task<IActionResult> CreateAdjustment(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CreateStockAdjustmentRequest request)
    {
        var userId = User.GetUserId();
        return (await service.CreateStockAdjustmentAsync(
            User.GetTenantId(),
            userId == Guid.Empty ? null : userId,
            request,
            idempotencyKey?.Trim())).ToActionResult();
    }

    [HttpGet("{id:guid}/movements")]
    public async Task<IActionResult> GetMovements(Guid id) =>
        (await service.GetProductMovementsAsync(User.GetTenantId(), id)).ToActionResult();

    [HttpGet("{id:guid}/defaults")]
    public async Task<IActionResult> GetDefaults(Guid id, [FromQuery] Guid? supplierId = null, CancellationToken ct = default) =>
        (await service.GetProductSmartDefaultsAsync(User.GetTenantId(), id, supplierId, ct)).ToActionResult();
}
