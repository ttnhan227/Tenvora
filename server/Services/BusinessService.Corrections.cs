using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Common;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;

namespace Tenvora.Api.Services;

public sealed partial class BusinessService
{
    public async Task<ApiResult<SaleSummaryDto>> CorrectSaleAsync(
        Guid tenantId, Guid saleId, Guid? userId, string idempotencyKey, CorrectSaleRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<SaleSummaryDto>.Validation(keyError, "idempotency_key_invalid");
        if (request.Items == null || request.Items.Count == 0)
            return ApiResult<SaleSummaryDto>.Validation(L("error.sale_items_required"), "sale_items_required");
        if (request.Items.Select(i => i.ProductId).Distinct().Count() != request.Items.Count)
            return ApiResult<SaleSummaryDto>.Validation(L("error.sale_duplicate_product"), "sale_duplicate_product");

        var requestHash = Hash(new { saleId, request });
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);

        var existing = await db.Sales.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash)
                return ApiResult<SaleSummaryDto>.Conflict(L("error.idempotency_conflict_sale"), "idempotency_conflict");
            var replay = await FindSale(tenantId, existing.Id, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<SaleSummaryDto>.Ok(MapSale(replay!));
        }

        var original = await FindSale(tenantId, saleId, false);
        if (original == null) return ApiResult<SaleSummaryDto>.NotFound(L("error.sale_not_found"));
        if (original.Status != SaleStatuses.Posted || original.ReplacedBySaleId.HasValue)
            return ApiResult<SaleSummaryDto>.Conflict(L("error.sale_cannot_correct"), "state_conflict");
        if (original.ReturnedAmount > 0m || original.Returns.Count > 0 || await db.SaleReturns.AnyAsync(r => r.TenantId == tenantId && r.SaleId == original.Id))
            return ApiResult<SaleSummaryDto>.Conflict(L("error.sale_has_returns"), "sale_has_returns");

        var currency = await Currency(tenantId);
        Customer? customer;
        if (request.IsWalkIn)
        {
            customer = await db.Customers.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsWalkIn && c.Status == "Active");
            if (customer == null)
            {
                customer = new Customer
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    Name = IsZeroDecimalCurrency(currency) ? "Khách lẻ" : "Walk-in Customer",
                    Status = "Active",
                    IsWalkIn = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                db.Customers.Add(customer);
            }
        }
        else if (request.CustomerId.HasValue)
        {
            customer = await db.Customers.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == request.CustomerId.Value && c.Status == "Active");
        }
        else
        {
            customer = null;
        }
        if (customer == null) return ApiResult<SaleSummaryDto>.Validation(L("error.sale_customer_required"), "sale_customer_required");

        var replacementProductIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var originalProductIds = original.Items.Select(i => i.ProductId).Distinct().ToList();
        var allProductIds = replacementProductIds.Union(originalProductIds).Distinct().ToList();
        var products = await db.Products.Where(p => p.TenantId == tenantId && allProductIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        foreach (var pid in replacementProductIds)
        {
            if (!products.TryGetValue(pid, out var p) || !p.IsActive)
                return ApiResult<SaleSummaryDto>.Validation(L("error.sale_products_unavailable"), "sale_products_unavailable");
            if (p.Currency != currency)
                return ApiResult<SaleSummaryDto>.Validation(L("error.sale_currency_mismatch"), "sale_currency_mismatch");
        }

        var restoredByProduct = original.Items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => Money(g.Sum(i => i.Quantity)));

        var preparedLines = new List<(Product Product, decimal Quantity, decimal UnitPrice, decimal LineTotal)>();
        foreach (var requested in request.Items)
        {
            if (requested.Quantity <= 0 || Scale(requested.Quantity) > 4)
                return ApiResult<SaleSummaryDto>.Validation(L("error.quantity_scale_invalid"), "quantity_invalid");
            var product = products[requested.ProductId];
            var restoredQty = restoredByProduct.GetValueOrDefault(product.Id, 0m);
            var availableAfterVoid = Money(product.StockQuantity + restoredQty);
            if (product.TrackInventory && availableAfterVoid < requested.Quantity)
                return ApiResult<SaleSummaryDto>.Validation(
                    L("error.insufficient_stock", product.Name, $"{availableAfterVoid:0.####}", $"{requested.Quantity:0.####}"),
                    "insufficient_stock");

            var unitPrice = requested.UnitPrice ?? product.DefaultPrice;
            if (unitPrice < 0 || !HasValidMonetaryScale(unitPrice, currency))
                return ApiResult<SaleSummaryDto>.Validation(
                    L(IsZeroDecimalCurrency(currency) ? "error.unit_price_vnd_invalid" : "error.unit_price_invalid"),
                    "unit_price_invalid");

            var roundedUnitPrice = RoundMoney(unitPrice, currency);
            var lineTotal = RoundMoney(requested.Quantity * roundedUnitPrice, currency);
            preparedLines.Add((product, requested.Quantity, roundedUnitPrice, lineTotal));
        }

        var subtotal = RoundMoney(preparedLines.Sum(l => l.LineTotal), currency);
        if (request.DiscountAmount < 0 || !HasValidMonetaryScale(request.DiscountAmount, currency) || request.DiscountAmount >= subtotal)
            return ApiResult<SaleSummaryDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.sale_discount_vnd_invalid" : "error.sale_discount_invalid"),
                "sale_discount_invalid");

        var discount = RoundMoney(request.DiscountAmount, currency);
        var replacementTotal = RoundMoney(subtotal - discount, currency);
        if (replacementTotal <= 0) return ApiResult<SaleSummaryDto>.Validation(L("error.sale_total_positive"), "sale_total_positive");

        if (request.PaymentAmount < 0 || request.PaymentAmount > replacementTotal || !HasValidMonetaryScale(request.PaymentAmount, currency))
            return ApiResult<SaleSummaryDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.sale_initial_payment_vnd_invalid" : "error.sale_initial_payment_invalid"),
                "payment_amount_invalid");

        var initialPayment = RoundMoney(request.PaymentAmount, currency);
        if (customer.IsWalkIn && initialPayment < replacementTotal)
            return ApiResult<SaleSummaryDto>.Validation(L("error.walkin_paid_in_full"), "walkin_paid_in_full");

        var now = DateTime.UtcNow;
        var soldAt = Utc(request.SoldAt ?? original.SoldAt);
        var dayStart = soldAt.Date;
        var next = await db.Sales.CountAsync(s => s.TenantId == tenantId && s.SoldAt >= dayStart && s.SoldAt < dayStart.AddDays(1)) + 1;
        var replacement = new Sale
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CustomerId = customer.Id,
            SaleNumber = $"SALE-{soldAt:yyyyMMdd}-{next:D4}",
            Currency = currency,
            TotalAmount = replacementTotal,
            DiscountAmount = discount,
            DueDate = request.DueDate.HasValue ? Utc(request.DueDate.Value) : null,
            Status = SaleStatuses.Posted,
            Notes = Clean(request.Notes),
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            SoldAt = soldAt,
            CreatedAt = now,
            UpdatedAt = now,
            ReplacesSaleId = original.Id,
            Customer = customer
        };

        // 1. Reverse original active payments
        var reasonText = Clean(request.Reason) ?? $"Replaced by {replacement.SaleNumber}";
        foreach (var payment in original.Payments.Where(p => !p.IsReversed))
        {
            payment.IsReversed = true;
            payment.ReversedAt = now;
            payment.ReversedByUserId = userId;
            payment.ReversalReason = reasonText;
        }

        // 2. Restore original tracked stock
        foreach (var (pid, qty) in restoredByProduct)
        {
            if (products.TryGetValue(pid, out var prod) && prod.TrackInventory)
            {
                prod.StockQuantity = Money(prod.StockQuantity + qty);
                prod.UpdatedAt = now;
            }
        }

        // 3. Deduct replacement tracked stock & attach replacement lines
        foreach (var (product, quantity, unitPrice, lineTotal) in preparedLines)
        {
            if (product.TrackInventory)
            {
                product.StockQuantity = Money(product.StockQuantity - quantity);
                product.UpdatedAt = now;
            }
            replacement.Items.Add(new SaleItem
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                SaleId = replacement.Id,
                ProductId = product.Id,
                ProductName = product.Name,
                Unit = product.Unit,
                Quantity = quantity,
                UnitPrice = unitPrice,
                UnitCost = RoundMoney(product.CostPrice, currency),
                LineTotal = lineTotal,
                Product = product
            });
        }

        if (initialPayment > 0)
        {
            replacement.Payments.Add(new Payment
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                SaleId = replacement.Id,
                CustomerId = customer.Id,
                Amount = initialPayment,
                Currency = currency,
                Method = NormalizeMethod(request.PaymentMethod),
                IdempotencyKey = $"{replacement.Id:N}:initial",
                RequestHash = requestHash,
                PaidAt = soldAt,
                CreatedAt = now,
                Customer = customer
            });
        }

        // 4. Mark original sale voided & linked
        original.Status = SaleStatuses.Voided;
        original.ReplacedBySaleId = replacement.Id;
        original.UpdatedAt = now;

        db.Sales.Add(replacement);
        await WebhookOutboxService.EnqueueAsync(
            db,
            tenantId,
            WebhookEventTypes.SaleRecorded,
            replacement.Id.ToString("N"),
            new
            {
                saleId = replacement.Id,
                saleNumber = replacement.SaleNumber,
                customerId = replacement.CustomerId,
                totalAmount = replacement.TotalAmount,
                currency = replacement.Currency,
                paidAmount = initialPayment,
                itemCount = replacement.Items.Count,
                soldAt = replacement.SoldAt,
                replacesSaleId = original.Id
            });

        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<SaleSummaryDto>.Ok(MapSale(replacement));
    }

    public async Task<ApiResult<PurchaseDto>> CorrectPurchaseAsync(
        Guid tenantId, Guid purchaseId, Guid? userId, string idempotencyKey, CorrectPurchaseRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<PurchaseDto>.Validation(keyError, "idempotency_key_invalid");
        if (request.Items == null || request.Items.Count == 0)
            return ApiResult<PurchaseDto>.Validation(L("error.purchase_items_required"), "purchase_items_required");

        var invoiceImage = NormalizeImageUrl(request.InvoiceImageDataUrl, tenantId, out var invoiceImageError);
        if (invoiceImageError != null) return ApiResult<PurchaseDto>.Validation(invoiceImageError, "image_invalid");

        var requestHash = Hash(new { purchaseId, request });
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);

        var existing = await db.Purchases.AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash)
                return ApiResult<PurchaseDto>.Conflict(L("error.idempotency_conflict_purchase"), "idempotency_conflict");
            var replay = await FindPurchase(tenantId, existing.Id, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<PurchaseDto>.Ok(MapPurchase(replay!));
        }

        var original = await FindPurchase(tenantId, purchaseId, false);
        if (original == null) return ApiResult<PurchaseDto>.NotFound(L("error.purchase_not_found"));
        if (original.Status != PurchaseStatuses.Posted || original.ReplacedByPurchaseId.HasValue)
            return ApiResult<PurchaseDto>.Conflict(L("error.purchase_cannot_correct"), "state_conflict");

        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == request.SupplierId && s.Status == "Active");
        if (supplier == null) return ApiResult<PurchaseDto>.Validation(L("error.purchase_supplier_required"), "purchase_supplier_required");

        var originalByProduct = original.Items
            .Where(i => i.ProductId.HasValue)
            .GroupBy(i => i.ProductId!.Value)
            .ToDictionary(g => g.Key, g => Money(g.Sum(i => i.Quantity)));

        var replacementProductIds = request.Items
            .Where(i => i.ProductId.HasValue)
            .Select(i => i.ProductId!.Value)
            .Distinct()
            .ToList();

        var allProductIds = originalByProduct.Keys.Union(replacementProductIds).Distinct().ToList();
        var products = await db.Products.Where(p => p.TenantId == tenantId && allProductIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        if (replacementProductIds.Any(id => !products.ContainsKey(id)))
            return ApiResult<PurchaseDto>.Validation(L("error.purchase_products_unavailable"), "purchase_products_unavailable");

        // Guard against reversing received stock that has already been sold
        foreach (var (productId, totalQuantity) in originalByProduct)
        {
            if (products.TryGetValue(productId, out var prod) && prod.TrackInventory && prod.StockQuantity < totalQuantity)
            {
                return ApiResult<PurchaseDto>.Conflict(
                    L("error.purchase_correct_stock_sold", prod.Name, $"{prod.StockQuantity:0.####}", $"{totalQuantity:0.####}"),
                    "purchase_stock_sold");
            }
        }

        var currency = await Currency(tenantId);
        var preparedLines = new List<(Guid? ProductId, Product? Product, string Description, string Unit, decimal Quantity, decimal UnitCost, decimal LineTotal)>();
        foreach (var requested in request.Items)
        {
            if (string.IsNullOrWhiteSpace(requested.Description) || string.IsNullOrWhiteSpace(requested.Unit))
                return ApiResult<PurchaseDto>.Validation(L("error.purchase_line_required"), "purchase_line_required");
            if (requested.Quantity <= 0 || requested.UnitCost < 0 || Scale(requested.Quantity) > 4 || !HasValidMonetaryScale(requested.UnitCost, currency))
                return ApiResult<PurchaseDto>.Validation(
                    L(IsZeroDecimalCurrency(currency) ? "error.purchase_line_vnd_invalid" : "error.purchase_line_invalid"),
                    "purchase_line_invalid");

            var roundedUnitCost = RoundMoney(requested.UnitCost, currency);
            var lineTotal = RoundMoney(requested.Quantity * roundedUnitCost, currency);
            var prod = requested.ProductId.HasValue ? products[requested.ProductId.Value] : null;
            preparedLines.Add((requested.ProductId, prod, requested.Description.Trim(), requested.Unit.Trim(), requested.Quantity, roundedUnitCost, lineTotal));
        }

        var replacementTotal = RoundMoney(preparedLines.Sum(l => l.LineTotal), currency);
        if (replacementTotal <= 0) return ApiResult<PurchaseDto>.Validation(L("error.purchase_total_positive"), "purchase_total_positive");

        if (request.PaymentAmount < 0 || request.PaymentAmount > replacementTotal || !HasValidMonetaryScale(request.PaymentAmount, currency))
            return ApiResult<PurchaseDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.purchase_initial_payment_vnd_invalid" : "error.purchase_initial_payment_invalid"),
                "payment_amount_invalid");

        var now = DateTime.UtcNow;
        var purchasedAt = Utc(request.PurchasedAt ?? original.PurchasedAt);
        var dayStart = purchasedAt.Date;
        var next = await db.Purchases.CountAsync(p => p.TenantId == tenantId && p.PurchasedAt >= dayStart && p.PurchasedAt < dayStart.AddDays(1)) + 1;
        var dueDate = request.DueDate ?? (supplier.PaymentTermsDays.HasValue ? purchasedAt.AddDays(supplier.PaymentTermsDays.Value) : (DateTime?)null);

        var replacement = new Purchase
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            SupplierId = supplier.Id,
            PurchaseNumber = $"PUR-{purchasedAt:yyyyMMdd}-{next:D4}",
            Currency = currency,
            TotalAmount = replacementTotal,
            Status = PurchaseStatuses.Posted,
            Notes = Clean(request.Notes),
            InvoiceImageDataUrl = invoiceImage ?? original.InvoiceImageDataUrl,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            DueDate = dueDate,
            PurchasedAt = purchasedAt,
            CreatedAt = now,
            UpdatedAt = now,
            ReplacesPurchaseId = original.Id,
            Supplier = supplier
        };

        // 1. Reverse original active payments
        var reasonText = Clean(request.Reason) ?? $"Replaced by {replacement.PurchaseNumber}";
        foreach (var payment in original.Payments.Where(p => !p.IsReversed))
        {
            payment.IsReversed = true;
            payment.ReversedAt = now;
            payment.ReversedByUserId = userId;
            payment.ReversalReason = reasonText;
        }

        // 2. Subtract original received stock
        foreach (var (productId, totalQuantity) in originalByProduct)
        {
            if (products.TryGetValue(productId, out var prod) && prod.TrackInventory)
            {
                prod.StockQuantity = Money(prod.StockQuantity - totalQuantity);
                prod.UpdatedAt = now;
            }
        }

        // 3. Add replacement received stock & attach lines
        foreach (var (productId, prod, description, unit, quantity, unitCost, lineTotal) in preparedLines)
        {
            if (prod != null)
            {
                if (prod.TrackInventory)
                    prod.StockQuantity = Money(prod.StockQuantity + quantity);
                if (unitCost > 0)
                    prod.CostPrice = unitCost;
                prod.UpdatedAt = now;
            }
            replacement.Items.Add(new PurchaseItem
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                PurchaseId = replacement.Id,
                ProductId = productId,
                Product = prod,
                Description = description,
                Unit = unit,
                Quantity = quantity,
                UnitCost = unitCost,
                LineTotal = lineTotal
            });
        }

        var initialPayment = RoundMoney(request.PaymentAmount, currency);
        if (initialPayment > 0)
        {
            replacement.Payments.Add(new PurchasePayment
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                PurchaseId = replacement.Id,
                SupplierId = supplier.Id,
                Amount = initialPayment,
                Currency = currency,
                Method = NormalizeMethod(request.PaymentMethod),
                IdempotencyKey = $"{replacement.Id:N}:initial",
                RequestHash = requestHash,
                PaidAt = purchasedAt,
                CreatedAt = now,
                Supplier = supplier
            });
        }

        // 4. Mark original purchase voided & linked
        original.Status = PurchaseStatuses.Voided;
        original.ReplacedByPurchaseId = replacement.Id;
        original.UpdatedAt = now;

        db.Purchases.Add(replacement);
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<PurchaseDto>.Ok(MapPurchase(replacement));
    }

    public async Task<ApiResult<ReversePaymentBatchResultDto>> ReverseCustomerPaymentBatchAsync(
        Guid tenantId, Guid customerId, Guid batchId, Guid? userId, ReversePaymentRequest? request = null)
    {
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var payments = await db.BusinessPayments
            .Where(p => p.TenantId == tenantId && p.CustomerId == customerId && p.PaymentBatchId == batchId)
            .ToListAsync();

        if (payments.Count == 0)
            return ApiResult<ReversePaymentBatchResultDto>.NotFound(L("error.payment_batch_not_found"));

        var active = payments.Where(p => !p.IsReversed).ToList();
        if (active.Count == 0)
            return ApiResult<ReversePaymentBatchResultDto>.Conflict(L("error.payment_batch_already_reversed"), "state_conflict");

        var now = DateTime.UtcNow;
        var reasonText = Clean(request?.Reason) ?? "Payment batch reversed by user";
        foreach (var payment in active)
        {
            payment.IsReversed = true;
            payment.ReversedAt = now;
            payment.ReversedByUserId = userId;
            payment.ReversalReason = reasonText;
        }

        var saleIds = active.Select(p => p.SaleId).Distinct().ToList();
        var affectedSales = await db.Sales
            .Where(s => s.TenantId == tenantId && saleIds.Contains(s.Id))
            .Include(s => s.Customer)
            .Include(s => s.Items)
            .Include(s => s.Payments)
            .OrderBy(s => s.SoldAt)
            .ThenBy(s => s.CreatedAt)
            .ToListAsync();

        foreach (var sale in affectedSales)
            sale.UpdatedAt = now;

        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();

        return ApiResult<ReversePaymentBatchResultDto>.Ok(new ReversePaymentBatchResultDto(
            batchId,
            active.Count,
            Money(active.Sum(p => p.Amount)),
            affectedSales.Select(MapSale).ToList()));
    }
}
