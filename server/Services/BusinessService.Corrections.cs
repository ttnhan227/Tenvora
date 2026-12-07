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
        if (keyError != null) return ApiResult<SaleSummaryDto>.Fail(keyError);
        if (request.Items == null || request.Items.Count == 0)
            return ApiResult<SaleSummaryDto>.Fail("Add at least one sale item.");
        if (request.Items.Select(i => i.ProductId).Distinct().Count() != request.Items.Count)
            return ApiResult<SaleSummaryDto>.Fail("Add each product only once per sale.");

        var requestHash = Hash(new { saleId, request });
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);

        var existing = await db.Sales.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash)
                return ApiResult<SaleSummaryDto>.Fail("This idempotency key was already used for a different sale.");
            var replay = await FindSale(tenantId, existing.Id, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<SaleSummaryDto>.Ok(MapSale(replay!));
        }

        var original = await FindSale(tenantId, saleId, false);
        if (original == null) return ApiResult<SaleSummaryDto>.Fail("Sale not found.");
        if (original.Status != SaleStatuses.Posted || original.ReplacedBySaleId.HasValue)
            return ApiResult<SaleSummaryDto>.Fail("Only posted sales that have not been voided or replaced can be corrected.");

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
        if (customer == null) return ApiResult<SaleSummaryDto>.Fail("Choose an active customer in this business.");

        var replacementProductIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var originalProductIds = original.Items.Select(i => i.ProductId).Distinct().ToList();
        var allProductIds = replacementProductIds.Union(originalProductIds).Distinct().ToList();
        var products = await db.Products.Where(p => p.TenantId == tenantId && allProductIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        foreach (var pid in replacementProductIds)
        {
            if (!products.TryGetValue(pid, out var p) || !p.IsActive)
                return ApiResult<SaleSummaryDto>.Fail("One or more products are unavailable in this business.");
            if (p.Currency != currency)
                return ApiResult<SaleSummaryDto>.Fail("All products must use the business currency.");
        }

        var restoredByProduct = original.Items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => Money(g.Sum(i => i.Quantity)));

        var preparedLines = new List<(Product Product, decimal Quantity, decimal UnitPrice, decimal LineTotal)>();
        foreach (var requested in request.Items)
        {
            if (requested.Quantity <= 0 || Scale(requested.Quantity) > 4)
                return ApiResult<SaleSummaryDto>.Fail("Quantity must be positive and may have at most four decimal places.");
            var product = products[requested.ProductId];
            var restoredQty = restoredByProduct.GetValueOrDefault(product.Id, 0m);
            var availableAfterVoid = Money(product.StockQuantity + restoredQty);
            if (product.TrackInventory && availableAfterVoid < requested.Quantity)
                return ApiResult<SaleSummaryDto>.Fail($"Insufficient stock for '{product.Name}'. Available: {availableAfterVoid:0.####}, Requested: {requested.Quantity:0.####}.");

            var unitPrice = requested.UnitPrice ?? product.DefaultPrice;
            if (unitPrice < 0 || !HasValidMonetaryScale(unitPrice, currency))
                return ApiResult<SaleSummaryDto>.Fail(IsZeroDecimalCurrency(currency)
                    ? "Unit price cannot be negative and must be a whole VND amount."
                    : "Unit price cannot be negative and may have at most four decimal places.");

            var roundedUnitPrice = RoundMoney(unitPrice, currency);
            var lineTotal = RoundMoney(requested.Quantity * roundedUnitPrice, currency);
            preparedLines.Add((product, requested.Quantity, roundedUnitPrice, lineTotal));
        }

        var replacementTotal = RoundMoney(preparedLines.Sum(l => l.LineTotal), currency);
        if (replacementTotal <= 0) return ApiResult<SaleSummaryDto>.Fail("Sale total must be greater than zero.");

        if (request.PaymentAmount < 0 || request.PaymentAmount > replacementTotal || !HasValidMonetaryScale(request.PaymentAmount, currency))
            return ApiResult<SaleSummaryDto>.Fail(IsZeroDecimalCurrency(currency)
                ? "Initial payment cannot be negative, must be a whole VND amount, and cannot exceed the sale total."
                : "Initial payment cannot be negative or exceed the sale total.");

        var initialPayment = RoundMoney(request.PaymentAmount, currency);
        if (customer.IsWalkIn && initialPayment < replacementTotal)
            return ApiResult<SaleSummaryDto>.Fail("Walk-in sales must be paid in full. Choose a named customer to record credit or partial payment.");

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
        if (keyError != null) return ApiResult<PurchaseDto>.Fail(keyError);
        if (request.Items == null || request.Items.Count == 0)
            return ApiResult<PurchaseDto>.Fail("Add at least one purchase item.");

        var invoiceImage = NormalizeImageUrl(request.InvoiceImageDataUrl, tenantId, out var invoiceImageError);
        if (invoiceImageError != null) return ApiResult<PurchaseDto>.Fail(invoiceImageError);

        var requestHash = Hash(new { purchaseId, request });
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);

        var existing = await db.Purchases.AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash)
                return ApiResult<PurchaseDto>.Fail("This idempotency key was already used for a different purchase.");
            var replay = await FindPurchase(tenantId, existing.Id, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<PurchaseDto>.Ok(MapPurchase(replay!));
        }

        var original = await FindPurchase(tenantId, purchaseId, false);
        if (original == null) return ApiResult<PurchaseDto>.Fail("Purchase not found.");
        if (original.Status != PurchaseStatuses.Posted || original.ReplacedByPurchaseId.HasValue)
            return ApiResult<PurchaseDto>.Fail("Only posted purchases that have not been voided or replaced can be corrected.");

        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == request.SupplierId && s.Status == "Active");
        if (supplier == null) return ApiResult<PurchaseDto>.Fail("Choose an active supplier in this business.");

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
            return ApiResult<PurchaseDto>.Fail("One or more selected products are unavailable in this business.");

        // Guard against reversing received stock that has already been sold
        foreach (var (productId, totalQuantity) in originalByProduct)
        {
            if (products.TryGetValue(productId, out var prod) && prod.TrackInventory && prod.StockQuantity < totalQuantity)
            {
                return ApiResult<PurchaseDto>.Fail($"Cannot correct purchase: Product '{prod.Name}' has only {prod.StockQuantity:0.####} in stock, but {totalQuantity:0.####} were received in this purchase. Some items have already been sold. Adjust sales or stock before correcting this purchase.");
            }
        }

        var currency = await Currency(tenantId);
        var preparedLines = new List<(Guid? ProductId, Product? Product, string Description, string Unit, decimal Quantity, decimal UnitCost, decimal LineTotal)>();
        foreach (var requested in request.Items)
        {
            if (string.IsNullOrWhiteSpace(requested.Description) || string.IsNullOrWhiteSpace(requested.Unit))
                return ApiResult<PurchaseDto>.Fail("Every purchase line needs a description and unit.");
            if (requested.Quantity <= 0 || requested.UnitCost < 0 || Scale(requested.Quantity) > 4 || !HasValidMonetaryScale(requested.UnitCost, currency))
                return ApiResult<PurchaseDto>.Fail(IsZeroDecimalCurrency(currency)
                    ? "Purchase quantities must be positive and unit costs must be non-negative whole VND amounts."
                    : "Purchase quantities must be positive and costs non-negative, with at most four decimal places.");

            var roundedUnitCost = RoundMoney(requested.UnitCost, currency);
            var lineTotal = RoundMoney(requested.Quantity * roundedUnitCost, currency);
            var prod = requested.ProductId.HasValue ? products[requested.ProductId.Value] : null;
            preparedLines.Add((requested.ProductId, prod, requested.Description.Trim(), requested.Unit.Trim(), requested.Quantity, roundedUnitCost, lineTotal));
        }

        var replacementTotal = RoundMoney(preparedLines.Sum(l => l.LineTotal), currency);
        if (replacementTotal <= 0) return ApiResult<PurchaseDto>.Fail("Purchase total must be greater than zero.");

        if (request.PaymentAmount < 0 || request.PaymentAmount > replacementTotal || !HasValidMonetaryScale(request.PaymentAmount, currency))
            return ApiResult<PurchaseDto>.Fail(IsZeroDecimalCurrency(currency)
                ? "Initial payment cannot be negative, must be a whole VND amount, and cannot exceed the purchase total."
                : "Initial payment cannot be negative or exceed the purchase total.");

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
            return ApiResult<ReversePaymentBatchResultDto>.Fail("Payment batch not found.");

        var active = payments.Where(p => !p.IsReversed).ToList();
        if (active.Count == 0)
            return ApiResult<ReversePaymentBatchResultDto>.Fail("All payments in this batch have already been reversed.");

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
