using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using Tenvora.Api.Common;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;

namespace Tenvora.Api.Services;

public sealed partial class BusinessService
{
    public async Task<ApiResult<StockAdjustmentDto>> CreateStockAdjustmentAsync(
        Guid tenantId, Guid? userId, CreateStockAdjustmentRequest request, string? idempotencyKey = null)
    {
        if (idempotencyKey != null && ValidateKey(idempotencyKey) is { } keyError)
            return ApiResult<StockAdjustmentDto>.Fail(keyError);
        if (request.TargetQuantity.HasValue)
        {
            if (request.TargetQuantity.Value < 0)
                return ApiResult<StockAdjustmentDto>.Fail("Target stock quantity cannot be negative.");
            if (Scale(request.TargetQuantity.Value) > 4)
                return ApiResult<StockAdjustmentDto>.Fail("Target stock quantity may have at most four decimal places.");
        }
        else
        {
            if (Scale(request.AdjustmentQuantity) > 4)
                return ApiResult<StockAdjustmentDto>.Fail("Adjustment quantity may have at most four decimal places.");
            if (request.AdjustmentQuantity == 0)
                return ApiResult<StockAdjustmentDto>.Fail("Adjustment quantity cannot be zero.");
        }

        var reason = request.Reason?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(reason))
            return ApiResult<StockAdjustmentDto>.Fail("Adjustment reason is required.");

        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        // A tenant-scoped deterministic record ID makes retries safe without
        // changing the schema or the IDs of existing adjustment history.
        var adjustmentId = idempotencyKey == null ? Guid.NewGuid()
            : new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"stock-adjustment:{tenantId:N}:{idempotencyKey}"))[..16]);
        var existing = await db.StockAdjustments.AsNoTracking().Include(a => a.Product)
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == adjustmentId);
        if (existing != null)
        {
            var matchesRequest = request.TargetQuantity.HasValue
                ? existing.ProductId == request.ProductId
                    && existing.QuantityAfter == Money(request.TargetQuantity.Value)
                    && existing.Reason == reason
                    && existing.Notes == Clean(request.Notes)
                : existing.ProductId == request.ProductId
                    && existing.AdjustmentQuantity == request.AdjustmentQuantity
                    && existing.Reason == reason
                    && existing.Notes == Clean(request.Notes);
            if (!matchesRequest)
                return ApiResult<StockAdjustmentDto>.Fail("This idempotency key was already used for a different stock adjustment.");
            return ApiResult<StockAdjustmentDto>.Ok(new(existing.Id, existing.ProductId,
                existing.Product?.Name ?? "Product", existing.Product?.Unit ?? "item", existing.QuantityBefore,
                existing.AdjustmentQuantity, existing.QuantityAfter, existing.Reason, existing.Notes,
                existing.UserId, existing.AdjustedAt, existing.CreatedAt));
        }
        var product = await db.Products.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == request.ProductId);
        if (product == null) return ApiResult<StockAdjustmentDto>.Fail("Product not found.");

        var before = product.StockQuantity;
        var delta = request.TargetQuantity.HasValue
            ? Money(request.TargetQuantity.Value - before)
            : Money(request.AdjustmentQuantity);
        if (delta == 0)
            return ApiResult<StockAdjustmentDto>.Fail("Adjustment quantity cannot be zero.");
        var after = request.TargetQuantity.HasValue
            ? Money(request.TargetQuantity.Value)
            : Money(before + delta);
        if (after < 0)
            return ApiResult<StockAdjustmentDto>.Fail($"Stock cannot become negative. Current: {before:0.####}, Adjustment: {delta:0.####}, Result: {after:0.####}.");

        product.StockQuantity = after;
        product.UpdatedAt = DateTime.UtcNow;

        var adjustment = new StockAdjustment
        {
            Id = adjustmentId,
            TenantId = tenantId,
            ProductId = product.Id,
            UserId = userId,
            QuantityBefore = before,
            AdjustmentQuantity = delta,
            QuantityAfter = after,
            Reason = reason,
            Notes = Clean(request.Notes),
            AdjustedAt = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
            Product = product
        };

        db.StockAdjustments.Add(adjustment);
        await WebhookOutboxService.EnqueueAsync(
            db,
            tenantId,
            WebhookEventTypes.InventoryAdjusted,
            adjustment.Id.ToString("N"),
            new
            {
                adjustmentId = adjustment.Id,
                productId = adjustment.ProductId,
                quantityBefore = adjustment.QuantityBefore,
                adjustmentQuantity = adjustment.AdjustmentQuantity,
                quantityAfter = adjustment.QuantityAfter,
                reason = adjustment.Reason,
                adjustedAt = adjustment.AdjustedAt
            });
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();

        return ApiResult<StockAdjustmentDto>.Ok(new StockAdjustmentDto(
            adjustment.Id,
            adjustment.ProductId,
            product.Name,
            product.Unit,
            adjustment.QuantityBefore,
            adjustment.AdjustmentQuantity,
            adjustment.QuantityAfter,
            adjustment.Reason,
            adjustment.Notes,
            adjustment.UserId,
            adjustment.AdjustedAt,
            adjustment.CreatedAt
        ));
    }

    public async Task<ApiResult<List<StockAdjustmentDto>>> GetStockAdjustmentsAsync(Guid tenantId, Guid? productId)
    {
        var query = db.StockAdjustments.AsNoTracking().Where(a => a.TenantId == tenantId).Include(a => a.Product).AsQueryable();
        if (productId.HasValue) query = query.Where(a => a.ProductId == productId.Value);
        var list = await query.OrderByDescending(a => a.AdjustedAt).ToListAsync();
        return ApiResult<List<StockAdjustmentDto>>.Ok(list.Select(a => new StockAdjustmentDto(
            a.Id,
            a.ProductId,
            a.Product?.Name ?? "Product",
            a.Product?.Unit ?? "item",
            a.QuantityBefore,
            a.AdjustmentQuantity,
            a.QuantityAfter,
            a.Reason,
            a.Notes,
            a.UserId,
            a.AdjustedAt,
            a.CreatedAt
        )).ToList());
    }

    public async Task<ApiResult<List<ProductStockMovementDto>>> GetProductMovementsAsync(Guid tenantId, Guid productId)
    {
        var product = await db.Products.AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == productId);
        if (product == null)
            return ApiResult<List<ProductStockMovementDto>>.Fail("Product not found.");

        var movements = new List<ProductStockMovementDto>();

        var saleItems = await db.SaleItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.ProductId == productId && i.Sale != null)
            .Include(i => i.Sale)
            .ThenInclude(s => s!.Customer)
            .ToListAsync();

        foreach (var item in saleItems)
        {
            var sale = item.Sale!;
            movements.Add(new ProductStockMovementDto(
                item.Id,
                product.Id,
                product.Name,
                product.Unit,
                "sale",
                Money(-item.Quantity),
                null,
                null,
                sale.SaleNumber,
                null,
                sale.Customer?.Name,
                sale.SoldAt
            ));

            if (string.Equals(sale.Status, SaleStatuses.Voided, StringComparison.OrdinalIgnoreCase))
            {
                var isAmendment = sale.ReplacedBySaleId.HasValue;
                var voidId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"sale-void:{item.Id:N}"))[..16]);
                movements.Add(new ProductStockMovementDto(
                    voidId,
                    product.Id,
                    product.Name,
                    product.Unit,
                    isAmendment ? "sale_amended" : "sale_void",
                    Money(item.Quantity),
                    null,
                    null,
                    sale.SaleNumber,
                    isAmendment ? "amended" : "voided",
                    sale.Notes ?? sale.Customer?.Name,
                    sale.UpdatedAt
                ));
            }
        }

        var purchaseItems = await db.PurchaseItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.ProductId == productId && i.Purchase != null)
            .Include(i => i.Purchase)
            .ThenInclude(p => p!.Supplier)
            .ToListAsync();

        foreach (var item in purchaseItems)
        {
            var purchase = item.Purchase!;
            movements.Add(new ProductStockMovementDto(
                item.Id,
                product.Id,
                product.Name,
                product.Unit,
                "purchase",
                Money(item.Quantity),
                null,
                null,
                purchase.PurchaseNumber,
                null,
                purchase.Supplier?.Name,
                purchase.PurchasedAt
            ));

            if (string.Equals(purchase.Status, PurchaseStatuses.Voided, StringComparison.OrdinalIgnoreCase))
            {
                var isAmendment = purchase.ReplacedByPurchaseId.HasValue;
                var voidId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"purchase-void:{item.Id:N}"))[..16]);
                movements.Add(new ProductStockMovementDto(
                    voidId,
                    product.Id,
                    product.Name,
                    product.Unit,
                    isAmendment ? "purchase_amended" : "purchase_void",
                    Money(-item.Quantity),
                    null,
                    null,
                    purchase.PurchaseNumber,
                    isAmendment ? "amended" : "voided",
                    purchase.Notes ?? purchase.Supplier?.Name,
                    purchase.UpdatedAt
                ));
            }
        }

        var adjustments = await db.StockAdjustments.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ProductId == productId)
            .ToListAsync();

        foreach (var adj in adjustments)
        {
            movements.Add(new ProductStockMovementDto(
                adj.Id,
                product.Id,
                product.Name,
                product.Unit,
                "adjustment",
                adj.AdjustmentQuantity,
                adj.QuantityBefore,
                adj.QuantityAfter,
                adj.Reason,
                adj.Reason,
                adj.Notes,
                adj.AdjustedAt
            ));
        }

        return ApiResult<List<ProductStockMovementDto>>.Ok(
            movements.OrderByDescending(m => m.OccurredAt).ToList());
    }
}
