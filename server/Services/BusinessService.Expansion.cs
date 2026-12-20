using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Common;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Models;
using Tenvora.Dtos;

namespace Tenvora.Api.Services;

public sealed partial class BusinessService
{
    private async Task<List<SupplierDto>> ProjectSuppliersAsync(
        Guid tenantId, IQueryable<Supplier> query, string currency)
    {
        var suppliers = await query.OrderBy(s => s.Name).ToListAsync();
        if (suppliers.Count == 0) return [];

        var supplierIds = suppliers.Select(s => s.Id).ToList();
        var purchaseStats = await db.Purchases.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.Status == PurchaseStatuses.Posted && supplierIds.Contains(p.SupplierId))
            .GroupBy(p => p.SupplierId)
            .Select(g => new
            {
                SupplierId = g.Key,
                TotalPurchases = g.Sum(p => p.TotalAmount),
                PurchaseCount = g.Count()
            })
            .ToDictionaryAsync(x => x.SupplierId);

        var paymentStats = await db.PurchasePayments.AsNoTracking()
            .Where(p => p.TenantId == tenantId && !p.IsReversed && p.Purchase != null && p.Purchase.Status == PurchaseStatuses.Posted && supplierIds.Contains(p.SupplierId))
            .GroupBy(p => p.SupplierId)
            .Select(g => new { SupplierId = g.Key, TotalPaid = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.SupplierId, x => x.TotalPaid);

        return suppliers.Select(s =>
        {
            var total = purchaseStats.TryGetValue(s.Id, out var ps) ? Money(ps.TotalPurchases) : 0m;
            var count = ps?.PurchaseCount ?? 0;
            var paid = paymentStats.TryGetValue(s.Id, out var pay) ? Money(pay) : 0m;
            return new SupplierDto(
                s.Id, s.Name, s.Phone, s.Email, s.Address, s.Notes,
                s.Status, currency, total, paid, Money(total - paid), count, s.CreatedAt, s.PaymentTermsDays, s.UpdatedAt);
        }).ToList();
    }

    public async Task<ApiResult<List<SupplierDto>>> GetSuppliersAsync(
        Guid tenantId, string? search, string? status, bool? hasBalance = null, string? sort = null)
    {
        var query = db.Suppliers.AsNoTracking().Where(s => s.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(s => s.Name.ToLower().Contains(term) ||
                (s.Phone != null && s.Phone.ToLower().Contains(term)) ||
                (s.Email != null && s.Email.ToLower().Contains(term)));
        }
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(s => s.Status == status);
        var currency = await Currency(tenantId);
        IEnumerable<SupplierDto> mapped = await ProjectSuppliersAsync(tenantId, query, currency);
        if (hasBalance == true) mapped = mapped.Where(s => s.OutstandingBalance > 0);
        else if (hasBalance == false) mapped = mapped.Where(s => s.OutstandingBalance <= 0);
        if (string.Equals(sort, "balance_desc", StringComparison.OrdinalIgnoreCase))
            mapped = mapped.OrderByDescending(s => s.OutstandingBalance).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase);
        return ApiResult<List<SupplierDto>>.Ok(mapped.ToList());
    }

    public async Task<ApiResult<SupplierDetailDto>> GetSupplierAsync(Guid tenantId, Guid supplierId)
    {
        var supplier = await db.Suppliers.AsNoTracking().Where(s => s.TenantId == tenantId && s.Id == supplierId)
            .Include(s => s.Purchases).ThenInclude(p => p.Items)
            .Include(s => s.Purchases).ThenInclude(p => p.Payments).FirstOrDefaultAsync();
        if (supplier == null) return ApiResult<SupplierDetailDto>.NotFound(L("error.supplier_not_found"));
        var purchases = supplier.Purchases.OrderByDescending(p => p.PurchasedAt).Select(MapPurchase).ToList();
        return ApiResult<SupplierDetailDto>.Ok(new(MapSupplier(supplier, await Currency(tenantId)), purchases,
            purchases.SelectMany(p => p.Payments).OrderByDescending(p => p.PaidAt).ToList()));
    }

    public async Task<ApiResult<SupplierStatementDto>> GetSupplierStatementAsync(
        Guid tenantId, Guid supplierId, DateTime? from, DateTime? to)
    {
        var supplier = await db.Suppliers.AsNoTracking()
            .Include(s => s.Purchases).ThenInclude(p => p.Payments)
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == supplierId);
        if (supplier == null) return ApiResult<SupplierStatementDto>.NotFound(L("error.supplier_not_found"));

        var currency = await Currency(tenantId);
        var supplierDto = MapSupplier(supplier, currency);

        var fromUtc = from.HasValue ? Utc(from.Value.Date) : (DateTime?)null;
        var toUtc = to.HasValue ? Utc(to.Value.Date.AddDays(1)) : (DateTime?)null;

        var allEvents = new List<(DateTime Date, string Type, string Reference, decimal Debit, decimal Credit, string? Notes, bool IsReversed)>();

        foreach (var purchase in supplier.Purchases.Where(p => p.Status == PurchaseStatuses.Posted))
        {
            allEvents.Add((purchase.PurchasedAt, "Purchase", purchase.PurchaseNumber, purchase.TotalAmount, 0m, purchase.Notes, false));
            foreach (var payment in purchase.Payments)
            {
                allEvents.Add((payment.PaidAt, "Payment", $"{purchase.PurchaseNumber} ({payment.Method})", 0m, payment.Amount, payment.Notes, payment.IsReversed));
                if (payment.IsReversed)
                {
                    allEvents.Add((payment.ReversedAt ?? payment.PaidAt, "Payment reversal", $"{purchase.PurchaseNumber} (Reversal)", payment.Amount, 0m, payment.ReversalReason ?? "Payment reversed", true));
                }
            }
        }

        var sorted = allEvents.OrderBy(e => e.Date).ToList();

        decimal openingBalance = 0m;
        var periodEntries = new List<SupplierStatementEntryDto>();
        decimal currentBalance = 0m;
        decimal totalDebits = 0m;
        decimal totalCredits = 0m;

        foreach (var ev in sorted)
        {
            if (fromUtc.HasValue && ev.Date < fromUtc.Value)
            {
                openingBalance = Money(openingBalance + ev.Debit - ev.Credit);
                currentBalance = openingBalance;
            }
            else if (!toUtc.HasValue || ev.Date < toUtc.Value)
            {
                currentBalance = Money(currentBalance + ev.Debit - ev.Credit);
                totalDebits = Money(totalDebits + ev.Debit);
                totalCredits = Money(totalCredits + ev.Credit);
                periodEntries.Add(new SupplierStatementEntryDto(
                    ev.Date,
                    ev.Type,
                    ev.Reference,
                    ev.Debit,
                    ev.Credit,
                    currentBalance,
                    ev.Notes,
                    ev.IsReversed
                ));
            }
        }

        var closingBalance = periodEntries.Count > 0 ? currentBalance : openingBalance;

        return ApiResult<SupplierStatementDto>.Ok(new SupplierStatementDto(
            supplierDto,
            fromUtc,
            toUtc,
            openingBalance,
            totalDebits,
            totalCredits,
            closingBalance,
            periodEntries
        ));
    }

    public async Task<ApiResult<SupplierDto>> CreateSupplierAsync(Guid tenantId, CreateSupplierRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return ApiResult<SupplierDto>.Validation(L("error.supplier_name_required"), "supplier_name_required");
        var supplier = new Supplier { Id = Guid.NewGuid(), TenantId = tenantId, Name = request.Name.Trim(),
            Phone = Clean(request.Phone), Email = Clean(request.Email)?.ToLowerInvariant(), Address = Clean(request.Address),
            Notes = Clean(request.Notes), Status = "Active", PaymentTermsDays = request.PaymentTermsDays, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();
        return ApiResult<SupplierDto>.Ok(MapSupplier(supplier, await Currency(tenantId)));
    }

    public async Task<ApiResult<SupplierDto>> UpdateSupplierAsync(Guid tenantId, Guid supplierId, UpdateSupplierRequest request)
    {
        var supplier = await db.Suppliers.Include(s => s.Purchases).ThenInclude(p => p.Payments)
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == supplierId);
        if (supplier == null) return ApiResult<SupplierDto>.NotFound(L("error.supplier_not_found"));
        if (IsStaleVersion(supplier.UpdatedAt, request.ExpectedUpdatedAtUtc))
            return ApiResult<SupplierDto>.Conflict(L("error.concurrency_conflict"), "concurrency_conflict");
        if (string.IsNullOrWhiteSpace(request.Name)) return ApiResult<SupplierDto>.Validation(L("error.supplier_name_required"), "supplier_name_required");
        if (request.Status is not ("Active" or "Archived")) return ApiResult<SupplierDto>.Validation(L("error.status_invalid"), "status_invalid");
        supplier.Name = request.Name.Trim(); supplier.Phone = Clean(request.Phone);
        supplier.Email = Clean(request.Email)?.ToLowerInvariant(); supplier.Address = Clean(request.Address);
        supplier.Notes = Clean(request.Notes); supplier.Status = request.Status; supplier.PaymentTermsDays = request.PaymentTermsDays; supplier.UpdatedAt = NextUpdatedAt(supplier.UpdatedAt);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApiResult<SupplierDto>.Conflict(L("error.concurrency_conflict"), "concurrency_conflict");
        }
        return ApiResult<SupplierDto>.Ok(MapSupplier(supplier, await Currency(tenantId)));
    }

    public async Task<ApiResult<RecordDeletionResultDto>> DeleteSupplierAsync(Guid tenantId, Guid supplierId)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == supplierId);
        if (supplier == null) return ApiResult<RecordDeletionResultDto>.NotFound(L("error.supplier_not_found"));

        var hasHistory = await db.Purchases.AnyAsync(p => p.TenantId == tenantId && p.SupplierId == supplierId)
            || await db.PurchasePayments.AnyAsync(p => p.TenantId == tenantId && p.SupplierId == supplierId);

        if (hasHistory)
        {
            supplier.Status = "Archived";
            supplier.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return ApiResult<RecordDeletionResultDto>.Ok(
                new(supplier.Id, supplier.Name, DeletedPermanently: false, Archived: true),
                "Supplier archived because it is linked to financial history.");
        }

        db.Suppliers.Remove(supplier);
        await db.SaveChangesAsync();
        return ApiResult<RecordDeletionResultDto>.Ok(
            new(supplier.Id, supplier.Name, DeletedPermanently: true, Archived: false),
            "Supplier deleted permanently.");
    }

    public async Task<ApiResult<List<PurchaseDto>>> GetPurchasesAsync(Guid tenantId, string? search, Guid? supplierId, DateTime? from, DateTime? to, string? status = null, string? paymentStatus = null)
    {
        var query = db.Purchases.AsNoTracking().Where(p => p.TenantId == tenantId)
            .Include(p => p.Supplier).Include(p => p.Items).Include(p => p.Payments).AsQueryable();
        if (supplierId.HasValue) query = query.Where(p => p.SupplierId == supplierId);
        if (from.HasValue) query = query.Where(p => p.PurchasedAt >= Utc(from.Value.Date));
        if (to.HasValue) query = query.Where(p => p.PurchasedAt < Utc(to.Value.Date.AddDays(1)));
        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = status.Trim().ToLower();
            query = query.Where(p => p.Status.ToLower() == normalizedStatus);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p => p.PurchaseNumber.ToLower().Contains(term) ||
                (p.Supplier != null && p.Supplier.Name.ToLower().Contains(term)) ||
                p.Items.Any(i => i.Description.ToLower().Contains(term)));
        }
        var mapped = (await query.OrderByDescending(p => p.PurchasedAt).ToListAsync()).Select(MapPurchase);
        if (!string.IsNullOrWhiteSpace(paymentStatus))
            mapped = mapped.Where(p => MatchesPaymentStatus(p.PaymentStatus, paymentStatus));
        return ApiResult<List<PurchaseDto>>.Ok(mapped.ToList());
    }

    public async Task<ApiResult<PurchaseDto>> GetPurchaseAsync(Guid tenantId, Guid purchaseId)
    {
        var purchase = await FindPurchase(tenantId, purchaseId, true);
        return purchase == null
            ? ApiResult<PurchaseDto>.NotFound(L("error.purchase_not_found"))
            : ApiResult<PurchaseDto>.Ok(MapPurchase(purchase));
    }

    public async Task<ApiResult<PurchaseDto>> CreatePurchaseAsync(Guid tenantId, string idempotencyKey, CreatePurchaseRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<PurchaseDto>.Validation(keyError, "idempotency_key_invalid");
        if (request.Items == null || request.Items.Count == 0) return ApiResult<PurchaseDto>.Validation(L("error.purchase_items_required"), "purchase_items_required");
        var productItems = request.Items.Where(i => i.ProductId.HasValue).ToList();
        if (productItems.Select(i => i.ProductId!.Value).Distinct().Count() != productItems.Count)
            return ApiResult<PurchaseDto>.Validation(L("error.purchase_duplicate_product"), "purchase_duplicate_product");
        var invoiceImage = NormalizeImageUrl(request.InvoiceImageDataUrl, tenantId, out var invoiceImageError);
        if (invoiceImageError != null) return ApiResult<PurchaseDto>.Validation(invoiceImageError, "image_invalid");
        var requestHash = Hash(request);
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var existing = await db.Purchases.AsNoTracking().FirstOrDefaultAsync(p => p.TenantId == tenantId && p.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash) return ApiResult<PurchaseDto>.Conflict(L("error.idempotency_conflict_purchase"), "idempotency_conflict");
            var replay = await FindPurchase(tenantId, existing.Id, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<PurchaseDto>.Ok(MapPurchase(replay!));
        }
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == request.SupplierId && s.Status == "Active");
        if (supplier == null) return ApiResult<PurchaseDto>.Validation(L("error.purchase_supplier_required"), "purchase_supplier_required");
        var productIds = request.Items.Where(i => i.ProductId.HasValue).Select(i => i.ProductId!.Value).Distinct().ToList();
        var products = await db.Products.Where(p => p.TenantId == tenantId && productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        if (products.Count != productIds.Count) return ApiResult<PurchaseDto>.Validation(L("error.purchase_products_unavailable"), "purchase_products_unavailable");
        var currency = await Currency(tenantId);
        if (products.Values.Any(p => !string.Equals(p.Currency, currency, StringComparison.OrdinalIgnoreCase)))
            return ApiResult<PurchaseDto>.Validation(L("error.sale_currency_mismatch"), "purchase_currency_mismatch");
        var purchasedAt = Utc(request.PurchasedAt ?? DateTime.UtcNow);
        var dayStart = purchasedAt.Date;
        var next = await db.Purchases.CountAsync(p => p.TenantId == tenantId && p.PurchasedAt >= dayStart && p.PurchasedAt < dayStart.AddDays(1)) + 1;
        var dueDate = request.DueDate ?? (supplier.PaymentTermsDays.HasValue ? purchasedAt.AddDays(supplier.PaymentTermsDays.Value) : (DateTime?)null);
        var purchase = new Purchase { Id = Guid.NewGuid(), TenantId = tenantId, SupplierId = supplier.Id,
            PurchaseNumber = $"PUR-{purchasedAt:yyyyMMdd}-{next:D4}", Currency = currency, Status = PurchaseStatuses.Posted,
            Notes = Clean(request.Notes), InvoiceImageDataUrl = invoiceImage, IdempotencyKey = idempotencyKey, RequestHash = requestHash,
            DueDate = dueDate,
            PurchasedAt = purchasedAt, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, Supplier = supplier };
        foreach (var requested in request.Items)
        {
            if (string.IsNullOrWhiteSpace(requested.Description) || string.IsNullOrWhiteSpace(requested.Unit))
                return ApiResult<PurchaseDto>.Validation(L("error.purchase_line_required"), "purchase_line_required");
            if (requested.Quantity <= 0 || requested.UnitCost < 0 || Scale(requested.Quantity) > 4 || !HasValidMonetaryScale(requested.UnitCost, currency))
                return ApiResult<PurchaseDto>.Validation(
                    L(IsZeroDecimalCurrency(currency) ? "error.purchase_line_vnd_invalid" : "error.purchase_line_invalid"),
                    "purchase_line_invalid");
            var roundedUnitCost = RoundMoney(requested.UnitCost, currency);
            if (requested.ProductId.HasValue && products.TryGetValue(requested.ProductId.Value, out var prod))
            {
                if (prod.TrackInventory)
                {
                    prod.StockQuantity = Money(prod.StockQuantity + requested.Quantity);
                }
                if (roundedUnitCost > 0)
                {
                    prod.CostPrice = roundedUnitCost;
                }
                prod.UpdatedAt = DateTime.UtcNow;
            }
            purchase.Items.Add(new PurchaseItem { Id = Guid.NewGuid(), TenantId = tenantId, PurchaseId = purchase.Id,
                ProductId = requested.ProductId, Product = requested.ProductId.HasValue ? products[requested.ProductId.Value] : null,
                Description = requested.Description.Trim(), Unit = requested.Unit.Trim(), Quantity = requested.Quantity,
                UnitCost = roundedUnitCost, LineTotal = RoundMoney(requested.Quantity * roundedUnitCost, currency) });
        }
        purchase.TotalAmount = RoundMoney(purchase.Items.Sum(i => i.LineTotal), currency);
        if (purchase.TotalAmount <= 0) return ApiResult<PurchaseDto>.Validation(L("error.purchase_total_positive"), "purchase_total_positive");
        if (request.PaymentAmount < 0 || request.PaymentAmount > purchase.TotalAmount || !HasValidMonetaryScale(request.PaymentAmount, currency))
            return ApiResult<PurchaseDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.purchase_initial_payment_vnd_invalid" : "error.purchase_initial_payment_invalid"),
                "payment_amount_invalid");
        if (request.PaymentAmount > 0) purchase.Payments.Add(new PurchasePayment { Id = Guid.NewGuid(), TenantId = tenantId,
            PurchaseId = purchase.Id, SupplierId = supplier.Id, Amount = RoundMoney(request.PaymentAmount, currency), Currency = purchase.Currency,
            Method = NormalizeMethod(request.PaymentMethod), IdempotencyKey = $"{purchase.Id:N}:initial", RequestHash = requestHash,
            PaidAt = purchasedAt, CreatedAt = DateTime.UtcNow, Supplier = supplier });
        db.Purchases.Add(purchase);
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<PurchaseDto>.Ok(MapPurchase(purchase));
    }

    public async Task<ApiResult<PurchaseDto>> RecordPurchasePaymentAsync(Guid tenantId, Guid purchaseId, string idempotencyKey, RecordPurchasePaymentRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<PurchaseDto>.Validation(keyError, "idempotency_key_invalid");
        var requestHash = Hash(new { purchaseId, request.Amount, request.Method, request.Reference, request.Notes, request.PaidAt });
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var existing = await db.PurchasePayments.AsNoTracking().FirstOrDefaultAsync(p => p.TenantId == tenantId && p.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash) return ApiResult<PurchaseDto>.Conflict(L("error.idempotency_conflict_supplier_payment"), "idempotency_conflict");
            var replay = await FindPurchase(tenantId, existing.PurchaseId, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<PurchaseDto>.Ok(MapPurchase(replay!));
        }
        var purchase = await FindPurchase(tenantId, purchaseId, false);
        if (purchase == null) return ApiResult<PurchaseDto>.NotFound(L("error.purchase_not_found"));
        if (purchase.Status != PurchaseStatuses.Posted) return ApiResult<PurchaseDto>.Conflict(L("error.purchase_cannot_receive_payments"), "state_conflict");
        var activePayments = purchase.Payments.Where(p => !p.IsReversed).ToList();
        var remaining = RoundMoney(purchase.TotalAmount - activePayments.Sum(p => p.Amount), purchase.Currency);
        if (request.Amount <= 0 || !HasValidMonetaryScale(request.Amount, purchase.Currency))
            return ApiResult<PurchaseDto>.Validation(
                L(IsZeroDecimalCurrency(purchase.Currency) ? "error.payment_amount_vnd_invalid" : "error.payment_amount_invalid"),
                "payment_amount_invalid");
        if (request.Amount > remaining)
            return ApiResult<PurchaseDto>.Validation(
                L("error.payment_exceeds_sale_balance", $"{remaining:0.####}"),
                "payment_exceeds_balance");
        var payment = new PurchasePayment { Id = Guid.NewGuid(), TenantId = tenantId, PurchaseId = purchase.Id,
            SupplierId = purchase.SupplierId, Amount = RoundMoney(request.Amount, purchase.Currency), Currency = purchase.Currency,
            Method = NormalizeMethod(request.Method), Reference = Clean(request.Reference), Notes = Clean(request.Notes),
            IdempotencyKey = idempotencyKey, RequestHash = requestHash, PaidAt = Utc(request.PaidAt ?? DateTime.UtcNow),
            CreatedAt = DateTime.UtcNow, Supplier = purchase.Supplier };
        purchase.Payments.Add(payment);
        db.PurchasePayments.Add(payment);
        purchase.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<PurchaseDto>.Ok(MapPurchase(purchase));
    }

    public async Task<ApiResult<PurchaseDto>> ReversePurchasePaymentAsync(
        Guid tenantId, Guid purchaseId, Guid paymentId, Guid? userId, ReversePaymentRequest request)
    {
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var purchase = await FindPurchase(tenantId, purchaseId, false);
        if (purchase == null) return ApiResult<PurchaseDto>.NotFound(L("error.purchase_not_found"));
        var payment = purchase.Payments.FirstOrDefault(p => p.Id == paymentId);
        if (payment == null) return ApiResult<PurchaseDto>.NotFound(L("error.supplier_payment_not_found"));
        if (payment.IsReversed) return ApiResult<PurchaseDto>.Conflict(L("error.payment_already_reversed"), "state_conflict");

        payment.IsReversed = true;
        payment.ReversedAt = DateTime.UtcNow;
        payment.ReversedByUserId = userId;
        payment.ReversalReason = Clean(request.Reason) ?? "Supplier payment reversed by user";
        purchase.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<PurchaseDto>.Ok(MapPurchase(purchase));
    }

    public async Task<ApiResult<PurchaseDto>> VoidPurchaseAsync(
        Guid tenantId, Guid purchaseId, Guid? userId = null, VoidPurchaseRequest? request = null)
    {
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var purchase = await FindPurchase(tenantId, purchaseId, false);
        if (purchase == null) return ApiResult<PurchaseDto>.NotFound(L("error.purchase_not_found"));
        if (purchase.Status == PurchaseStatuses.Voided) return ApiResult<PurchaseDto>.Ok(MapPurchase(purchase));

        var activePayments = purchase.Payments.Where(p => !p.IsReversed).ToList();
        if (activePayments.Count > 0)
        {
            if (request == null || !request.ReversePayments)
                return ApiResult<PurchaseDto>.Conflict(L("error.purchase_void_active_payments"), "purchase_has_active_payments");

            foreach (var payment in activePayments)
            {
                payment.IsReversed = true;
                payment.ReversedAt = DateTime.UtcNow;
                payment.ReversedByUserId = userId;
                payment.ReversalReason = Clean(request.Reason) ?? $"Reversed due to voiding purchase {purchase.PurchaseNumber}";
            }
        }

        var productIds = purchase.Items.Where(i => i.ProductId.HasValue).Select(i => i.ProductId!.Value).Distinct().ToList();
        var products = await db.Products.Where(p => p.TenantId == tenantId && productIds.Contains(p.Id)).ToListAsync();

        var requiredByProduct = purchase.Items
            .Where(i => i.ProductId.HasValue)
            .GroupBy(i => i.ProductId!.Value)
            .ToDictionary(g => g.Key, g => Money(g.Sum(i => i.Quantity)));

        // Check if any product has already had received units sold
        foreach (var (productId, totalQuantity) in requiredByProduct)
        {
            var prod = products.FirstOrDefault(p => p.Id == productId);
            if (prod != null && prod.TrackInventory)
            {
                if (prod.StockQuantity < totalQuantity)
                {
                    return ApiResult<PurchaseDto>.Conflict(
                        L("error.purchase_void_stock_sold", prod.Name, $"{prod.StockQuantity:0.####}", $"{totalQuantity:0.####}"),
                        "purchase_stock_sold");
                }
            }
        }

        foreach (var (productId, totalQuantity) in requiredByProduct)
        {
            var prod = products.FirstOrDefault(p => p.Id == productId);
            if (prod != null && prod.TrackInventory)
            {
                prod.StockQuantity = Money(prod.StockQuantity - totalQuantity);
                prod.UpdatedAt = DateTime.UtcNow;
            }
        }

        purchase.Status = PurchaseStatuses.Voided;
        purchase.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<PurchaseDto>.Ok(MapPurchase(purchase));
    }

    public async Task<ApiResult<List<BusinessExpenseDto>>> GetBusinessExpensesAsync(Guid tenantId, string? search, string? category, DateTime? from, DateTime? to)
    {
        var query = db.BusinessExpenses.AsNoTracking().Where(e => e.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); query = query.Where(e => (e.Description != null && e.Description.ToLower().Contains(term)) || e.Category.ToLower().Contains(term)); }
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(e => e.Category == category);
        if (from.HasValue) query = query.Where(e => e.ExpenseDate >= Utc(from.Value));
        if (to.HasValue) query = query.Where(e => e.ExpenseDate < Utc(to.Value.Date.AddDays(1)));
        return ApiResult<List<BusinessExpenseDto>>.Ok((await query.OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.CreatedAt).ToListAsync()).Select(MapExpense).ToList());
    }

    public async Task<ApiResult<BusinessExpenseDto>> CreateBusinessExpenseAsync(Guid tenantId, string idempotencyKey, CreateBusinessExpenseRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<BusinessExpenseDto>.Validation(keyError, "idempotency_key_invalid");
        var category = request.Category?.Trim();
        if (string.IsNullOrWhiteSpace(category)) return ApiResult<BusinessExpenseDto>.Validation(L("error.expense_category_required"), "expense_category_required");
        var currency = await Currency(tenantId);
        if (request.Amount <= 0 || !HasValidMonetaryScale(request.Amount, currency))
            return ApiResult<BusinessExpenseDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.expense_amount_vnd_invalid" : "error.expense_amount_invalid"),
                "expense_amount_invalid");
        var receiptImage = NormalizeImageUrl(request.ReceiptImageDataUrl, tenantId, out var receiptImageError);
        if (receiptImageError != null) return ApiResult<BusinessExpenseDto>.Validation(receiptImageError, "image_invalid");
        var hash = Hash(request);
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var existing = await db.BusinessExpenses.AsNoTracking().FirstOrDefaultAsync(e => e.TenantId == tenantId && e.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != hash) return ApiResult<BusinessExpenseDto>.Conflict(L("error.idempotency_conflict_expense"), "idempotency_conflict");
            if (write != null) await write.CommitAsync();
            return ApiResult<BusinessExpenseDto>.Ok(MapExpense(existing));
        }
        var date = Utc(request.ExpenseDate ?? DateTime.UtcNow);
        if (date > DateTime.UtcNow.AddDays(1)) return ApiResult<BusinessExpenseDto>.Validation(L("error.expense_date_future"), "expense_date_future");
        var expense = new BusinessExpense { Id = Guid.NewGuid(), TenantId = tenantId, Category = category,
            Amount = RoundMoney(request.Amount, currency), Currency = currency, Description = Clean(request.Description), ReceiptImageDataUrl = receiptImage,
            IdempotencyKey = idempotencyKey, RequestHash = hash, ExpenseDate = date, CreatedAt = DateTime.UtcNow };
        db.BusinessExpenses.Add(expense); await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<BusinessExpenseDto>.Ok(MapExpense(expense));
    }

    public async Task<ApiResult<BusinessExpenseDto>> UpdateBusinessExpenseAsync(Guid tenantId, Guid expenseId, UpdateBusinessExpenseRequest request)
    {
        var category = request.Category?.Trim();
        if (string.IsNullOrWhiteSpace(category)) return ApiResult<BusinessExpenseDto>.Validation(L("error.expense_category_required"), "expense_category_required");
        if (request.Amount <= 0 || Scale(request.Amount) > 4) return ApiResult<BusinessExpenseDto>.Validation(L("error.expense_amount_invalid"), "expense_amount_invalid");
        var receiptImage = NormalizeImageUrl(request.ReceiptImageDataUrl, tenantId, out var receiptImageError);
        if (receiptImageError != null) return ApiResult<BusinessExpenseDto>.Validation(receiptImageError, "image_invalid");

        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var expense = await db.BusinessExpenses.FirstOrDefaultAsync(e => e.TenantId == tenantId && e.Id == expenseId);
        if (expense == null) return ApiResult<BusinessExpenseDto>.NotFound(L("error.expense_not_found"));
        if (!HasValidMonetaryScale(request.Amount, expense.Currency))
            return ApiResult<BusinessExpenseDto>.Validation(
                L(IsZeroDecimalCurrency(expense.Currency) ? "error.expense_amount_vnd_invalid" : "error.expense_amount_invalid"),
                "expense_amount_invalid");
        var date = Utc(request.ExpenseDate ?? expense.ExpenseDate);
        if (date > DateTime.UtcNow.AddDays(1)) return ApiResult<BusinessExpenseDto>.Validation(L("error.expense_date_future"), "expense_date_future");

        expense.Category = category;
        expense.Amount = RoundMoney(request.Amount, expense.Currency);
        expense.Description = Clean(request.Description);
        if (request.RemoveReceiptImage) expense.ReceiptImageDataUrl = null;
        else if (receiptImage != null) expense.ReceiptImageDataUrl = receiptImage;
        expense.ExpenseDate = date;
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();

        return ApiResult<BusinessExpenseDto>.Ok(MapExpense(expense));
    }

    public async Task<ApiResult> DeleteBusinessExpenseAsync(Guid tenantId, Guid expenseId)
    {
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var expense = await db.BusinessExpenses.FirstOrDefaultAsync(e => e.TenantId == tenantId && e.Id == expenseId);
        if (expense == null) return ApiResult.NotFound(L("error.expense_not_found"));

        db.BusinessExpenses.Remove(expense);
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();

        return ApiResult.Ok();
    }

    public async Task<ApiResult<BusinessDashboardDto>> GetDashboardAsync(Guid tenantId, string? period = "today", DateTime? from = null, DateTime? to = null)
    {
        var nowUtc = DateTime.UtcNow;
        var (currency, tz) = await TenantContextAsync(tenantId);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, tz);
        var localToday = localNow.Date;
        var todayStart = LocalDateStartToUtc(localToday, tz);
        var todayEnd = LocalDateStartToUtc(localToday.AddDays(1), tz);
        var normalizedPeriod = (period ?? "today").Trim().ToLowerInvariant();

        DateTime periodStart;
        DateTime periodEnd = todayEnd;
        var isCustomRange = from.HasValue || to.HasValue;

        if (from.HasValue && to.HasValue && Utc(from.Value).Date > Utc(to.Value).Date)
        {
            return ApiResult<BusinessDashboardDto>.Validation(L("error.invalid_date_range"), "invalid_date_range");
        }

        if (isCustomRange)
        {
            periodStart = from.HasValue ? LocalDateStartToUtc(from.Value.Date, tz) : DateTime.MinValue;
            periodEnd = to.HasValue ? LocalDateStartToUtc(to.Value.Date.AddDays(1), tz) : todayEnd;
            normalizedPeriod = "custom";
        }
        else
        {
            switch (normalizedPeriod)
            {
                case "week":
                    var diff = (7 + (int)localNow.DayOfWeek - (int)DayOfWeek.Monday) % 7;
                    periodStart = LocalDateStartToUtc(localToday.AddDays(-diff), tz);
                    periodEnd = todayEnd;
                    break;
                case "month":
                    periodStart = LocalDateStartToUtc(new DateTime(localToday.Year, localToday.Month, 1), tz);
                    periodEnd = todayEnd;
                    break;
                case "last_month":
                    var prevMonth = localToday.AddMonths(-1);
                    periodStart = LocalDateStartToUtc(new DateTime(prevMonth.Year, prevMonth.Month, 1), tz);
                    periodEnd = LocalDateStartToUtc(new DateTime(localToday.Year, localToday.Month, 1), tz);
                    break;
                case "quarter":
                    var quarterStartMonth = ((localToday.Month - 1) / 3) * 3 + 1;
                    periodStart = LocalDateStartToUtc(new DateTime(localToday.Year, quarterStartMonth, 1), tz);
                    periodEnd = todayEnd;
                    break;
                case "year":
                    periodStart = LocalDateStartToUtc(new DateTime(localToday.Year, 1, 1), tz);
                    periodEnd = todayEnd;
                    break;
                case "all":
                    periodStart = DateTime.MinValue;
                    periodEnd = DateTime.MaxValue;
                    break;
                case "today":
                default:
                    normalizedPeriod = "today";
                    periodStart = todayStart;
                    periodEnd = todayEnd;
                    break;
            }
        }

        var postedSales = db.Sales.AsNoTracking().Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted);
        var activeSalePayments = db.BusinessPayments.AsNoTracking().Where(p => p.TenantId == tenantId && !p.IsReversed && p.Sale != null && p.Sale.Status == SaleStatuses.Posted);
        var postedPurchases = db.Purchases.AsNoTracking().Where(p => p.TenantId == tenantId && p.Status == PurchaseStatuses.Posted);
        var activePurchasePayments = db.PurchasePayments.AsNoTracking().Where(p => p.TenantId == tenantId && !p.IsReversed && p.Purchase != null && p.Purchase.Status == PurchaseStatuses.Posted);
        var tenantExpenses = db.BusinessExpenses.AsNoTracking().Where(e => e.TenantId == tenantId);

        var todaySalesAmount = Money(await postedSales
            .Where(s => s.SoldAt >= todayStart && s.SoldAt < todayEnd)
            .SumAsync(s => (decimal?)(s.TotalAmount > s.ReturnedAmount ? s.TotalAmount - s.ReturnedAmount : 0m)) ?? 0m);
        var todayPaymentsAmount = Money(await activeSalePayments
            .Where(p => p.PaidAt >= todayStart && p.PaidAt < todayEnd)
            .SumAsync(p => (decimal?)p.Amount) ?? 0m);
        var todayPurchasesAmount = Money(await postedPurchases
            .Where(p => p.PurchasedAt >= todayStart && p.PurchasedAt < todayEnd)
            .SumAsync(p => (decimal?)p.TotalAmount) ?? 0m);
        var todaySupplierPaymentsAmount = Money(await activePurchasePayments
            .Where(p => p.PaidAt >= todayStart && p.PaidAt < todayEnd)
            .SumAsync(p => (decimal?)p.Amount) ?? 0m);
        var todayExpensesAmount = Money(await tenantExpenses
            .Where(e => e.ExpenseDate >= todayStart && e.ExpenseDate < todayEnd)
            .SumAsync(e => (decimal?)e.Amount) ?? 0m);

        var periodSalesAmount = Money(await postedSales
            .Where(s => s.SoldAt >= periodStart && s.SoldAt < periodEnd)
            .SumAsync(s => (decimal?)(s.TotalAmount > s.ReturnedAmount ? s.TotalAmount - s.ReturnedAmount : 0m)) ?? 0m);
        var grossPeriodCogs = await db.SaleItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.Sale != null && i.Sale.Status == SaleStatuses.Posted && i.Sale.SoldAt >= periodStart && i.Sale.SoldAt < periodEnd && i.UnitCost != null)
            .SumAsync(i => (decimal?)(i.Quantity * i.UnitCost!.Value)) ?? 0m;
        var returnedPeriodCogs = await db.SaleReturnItems.AsNoTracking()
            .Where(ri => ri.TenantId == tenantId
                && ri.SaleReturn != null
                && ri.SaleReturn.RestockInventory
                && ri.SaleItem != null
                && ri.SaleItem.UnitCost != null
                && ri.SaleItem.Sale != null
                && ri.SaleItem.Sale.Status == SaleStatuses.Posted
                && ri.SaleItem.Sale.SoldAt >= periodStart
                && ri.SaleItem.Sale.SoldAt < periodEnd)
            .SumAsync(ri => (decimal?)(ri.Quantity * ri.SaleItem!.UnitCost!.Value)) ?? 0m;
        var periodCogsAmount = Money(Math.Max(0m, grossPeriodCogs - returnedPeriodCogs));
        var periodPaymentsAmount = Money(await activeSalePayments
            .Where(p => p.PaidAt >= periodStart && p.PaidAt < periodEnd)
            .SumAsync(p => (decimal?)p.Amount) ?? 0m);
        var periodPurchasesAmount = Money(await postedPurchases
            .Where(p => p.PurchasedAt >= periodStart && p.PurchasedAt < periodEnd)
            .SumAsync(p => (decimal?)p.TotalAmount) ?? 0m);
        var periodSupplierPaymentsAmount = Money(await activePurchasePayments
            .Where(p => p.PaidAt >= periodStart && p.PaidAt < periodEnd)
            .SumAsync(p => (decimal?)p.Amount) ?? 0m);
        var periodExpensesAmount = Money(await tenantExpenses
            .Where(e => e.ExpenseDate >= periodStart && e.ExpenseDate < periodEnd)
            .SumAsync(e => (decimal?)e.Amount) ?? 0m);
        var periodGrossProfit = Money(periodSalesAmount - periodCogsAmount);
        var periodNetProfit = Money(periodGrossProfit - periodExpensesAmount);
        var inventoryValuation = Money(await db.Products.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive && p.TrackInventory)
            .SumAsync(p => (decimal?)(p.StockQuantity * p.CostPrice)) ?? 0m);

        var salesByCustomer = await postedSales
            .GroupBy(s => s.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key,
                TotalSales = g.Sum(s => s.TotalAmount > s.ReturnedAmount ? s.TotalAmount - s.ReturnedAmount : 0m),
                SalesCount = g.Count()
            })
            .ToListAsync();
        var paymentsByCustomer = await activeSalePayments
            .GroupBy(p => p.CustomerId)
            .Select(g => new { CustomerId = g.Key, TotalPaid = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.CustomerId, x => x.TotalPaid);

        var customerBalances = salesByCustomer.Select(x =>
        {
            var total = Money(x.TotalSales);
            var paid = paymentsByCustomer.TryGetValue(x.CustomerId, out var p) ? Money(p) : 0m;
            var outstanding = Money(Math.Max(0m, total - paid));
            return (x.CustomerId, Total: total, Paid: paid, Outstanding: outstanding, x.SalesCount);
        }).ToList();

        var totalOutstandingCustomers = Money(customerBalances.Sum(x => x.Outstanding));
        var topCustomerBalances = customerBalances.Where(x => x.Outstanding > 0).OrderByDescending(x => x.Outstanding).Take(5).ToList();
        var topCustomerIds = topCustomerBalances.Select(x => x.CustomerId).ToList();
        var topCustomerEntities = topCustomerIds.Count == 0
            ? new Dictionary<Guid, Customer>()
            : await db.Customers.AsNoTracking().Where(c => c.TenantId == tenantId && topCustomerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
        var customers = topCustomerBalances
            .Where(x => topCustomerEntities.ContainsKey(x.CustomerId))
            .Select(x =>
            {
                var c = topCustomerEntities[x.CustomerId];
                return new BusinessCustomerDto(
                    c.Id, c.Name, c.Phone, c.Email, c.Address, c.Notes,
                    c.Status, currency, x.Total, x.Paid, x.Outstanding, x.SalesCount, c.CreatedAt, c.IsWalkIn, c.UpdatedAt);
            })
            .ToList();

        var purchasesBySupplier = await postedPurchases
            .GroupBy(p => p.SupplierId)
            .Select(g => new
            {
                SupplierId = g.Key,
                TotalPurchases = g.Sum(p => p.TotalAmount),
                PurchaseCount = g.Count()
            })
            .ToListAsync();
        var paymentsBySupplier = await activePurchasePayments
            .GroupBy(p => p.SupplierId)
            .Select(g => new { SupplierId = g.Key, TotalPaid = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.SupplierId, x => x.TotalPaid);

        var supplierBalances = purchasesBySupplier.Select(x =>
        {
            var total = Money(x.TotalPurchases);
            var paid = paymentsBySupplier.TryGetValue(x.SupplierId, out var p) ? Money(p) : 0m;
            var outstanding = Money(total - paid);
            return (x.SupplierId, Total: total, Paid: paid, Outstanding: outstanding, x.PurchaseCount);
        }).ToList();

        var totalOutstandingSuppliers = Money(supplierBalances.Sum(x => x.Outstanding));
        var topSupplierBalances = supplierBalances.Where(x => x.Outstanding > 0).OrderByDescending(x => x.Outstanding).Take(5).ToList();
        var topSupplierIds = topSupplierBalances.Select(x => x.SupplierId).ToList();
        var topSupplierEntities = topSupplierIds.Count == 0
            ? new Dictionary<Guid, Supplier>()
            : await db.Suppliers.AsNoTracking().Where(s => s.TenantId == tenantId && topSupplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id);
        var suppliers = topSupplierBalances
            .Where(x => topSupplierEntities.ContainsKey(x.SupplierId))
            .Select(x =>
            {
                var s = topSupplierEntities[x.SupplierId];
                return new SupplierDto(
                    s.Id, s.Name, s.Phone, s.Email, s.Address, s.Notes,
                    s.Status, currency, x.Total, x.Paid, x.Outstanding, x.PurchaseCount, s.CreatedAt, s.PaymentTermsDays, s.UpdatedAt);
            })
            .ToList();

        var recentSalesQuery = isCustomRange ? postedSales.Where(s => s.SoldAt >= periodStart && s.SoldAt < periodEnd) : postedSales;
        var recentSalePaymentsQuery = isCustomRange ? activeSalePayments.Where(p => p.PaidAt >= periodStart && p.PaidAt < periodEnd) : activeSalePayments;
        var recentPurchasesQuery = isCustomRange ? postedPurchases.Where(p => p.PurchasedAt >= periodStart && p.PurchasedAt < periodEnd) : postedPurchases;
        var recentPurchasePaymentsQuery = isCustomRange ? activePurchasePayments.Where(p => p.PaidAt >= periodStart && p.PaidAt < periodEnd) : activePurchasePayments;
        var recentExpensesQuery = isCustomRange ? tenantExpenses.Where(e => e.ExpenseDate >= periodStart && e.ExpenseDate < periodEnd) : tenantExpenses;

        var recentSalesActivity = await recentSalesQuery
            .OrderByDescending(s => s.SoldAt).Take(10)
            .Select(s => new BusinessActivityDto("Sale", s.Id, s.Customer != null ? s.Customer.Name : "Customer", s.SaleNumber, s.TotalAmount, s.SoldAt))
            .ToListAsync();
        var recentSalePaymentsActivity = await recentSalePaymentsQuery
            .OrderByDescending(p => p.PaidAt).Take(10)
            .Select(p => new BusinessActivityDto("Customer payment", p.Id, p.Customer != null ? p.Customer.Name : "Customer", p.Sale != null ? p.Sale.SaleNumber : "", p.Amount, p.PaidAt))
            .ToListAsync();
        var recentPurchasesActivity = await recentPurchasesQuery
            .OrderByDescending(p => p.PurchasedAt).Take(10)
            .Select(p => new BusinessActivityDto("Purchase", p.Id, p.Supplier != null ? p.Supplier.Name : "Supplier", p.PurchaseNumber, p.TotalAmount, p.PurchasedAt))
            .ToListAsync();
        var recentPurchasePaymentsActivity = await recentPurchasePaymentsQuery
            .OrderByDescending(p => p.PaidAt).Take(10)
            .Select(p => new BusinessActivityDto("Supplier payment", p.Id, p.Supplier != null ? p.Supplier.Name : "Supplier", p.Purchase != null ? p.Purchase.PurchaseNumber : "", p.Amount, p.PaidAt))
            .ToListAsync();
        var recentExpensesActivity = await recentExpensesQuery
            .OrderByDescending(e => e.ExpenseDate).Take(10)
            .Select(e => new BusinessActivityDto("Expense", e.Id, e.Category, e.Description ?? "Expense", e.Amount, e.ExpenseDate))
            .ToListAsync();

        var activity = recentSalesActivity
            .Concat(recentSalePaymentsActivity)
            .Concat(recentPurchasesActivity)
            .Concat(recentPurchasePaymentsActivity)
            .Concat(recentExpensesActivity)
            .OrderByDescending(a => a.OccurredAt)
            .Take(10)
            .ToList();

        return ApiResult<BusinessDashboardDto>.Ok(new(
            currency,
            todaySalesAmount,
            todayPaymentsAmount,
            todayPurchasesAmount,
            todaySupplierPaymentsAmount,
            todayExpensesAmount,
            totalOutstandingCustomers,
            totalOutstandingSuppliers,
            customers,
            suppliers,
            activity,
            normalizedPeriod,
            periodSalesAmount,
            periodCogsAmount,
            periodPaymentsAmount,
            periodPurchasesAmount,
            periodSupplierPaymentsAmount,
            periodExpensesAmount,
            periodNetProfit,
            periodGrossProfit,
            inventoryValuation
        ));
    }

    private async Task<Purchase?> FindPurchase(Guid tenantId, Guid id, bool noTracking)
    {
        var query = db.Purchases.Where(p => p.TenantId == tenantId && p.Id == id)
            .Include(p => p.Supplier).Include(p => p.Items).Include(p => p.Payments).AsQueryable();
        return await (noTracking ? query.AsNoTracking() : query).FirstOrDefaultAsync();
    }
    private static SupplierDto MapSupplier(Supplier s, string currency) => MapDashboardSupplier(s, s.Purchases.Where(p => p.Status == PurchaseStatuses.Posted).ToList(), currency);
    private static SupplierDto MapDashboardSupplier(Supplier s, List<Purchase> purchases, string currency)
    { var total = Money(purchases.Sum(p => p.TotalAmount)); var paid = Money(purchases.SelectMany(p => p.Payments.Where(p => !p.IsReversed)).Sum(p => p.Amount)); return new(s.Id, s.Name, s.Phone, s.Email, s.Address, s.Notes, s.Status, currency, total, paid, Money(total - paid), purchases.Count, s.CreatedAt, s.PaymentTermsDays, s.UpdatedAt); }
    private static PurchaseDto MapPurchase(Purchase p)
    { var paid = Money(p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)); var balance = p.Status == PurchaseStatuses.Voided ? 0m : Money(p.TotalAmount - paid); return new(p.Id, p.PurchaseNumber, p.SupplierId, p.Supplier?.Name ?? "Supplier", p.Currency, p.TotalAmount, paid, balance, p.Status == PurchaseStatuses.Voided ? PurchaseStatuses.Voided : balance == 0 ? "Paid" : paid > 0 ? "Partially paid" : "Unpaid", p.Status, p.Notes, p.PurchasedAt, p.CreatedAt, p.Items.Select(i => new PurchaseItemDto(i.Id, i.ProductId, i.Description, i.Unit, i.Quantity, i.UnitCost, i.LineTotal)).ToList(), p.Payments.OrderByDescending(x => x.PaidAt).Select(x => new PurchasePaymentDto(x.Id, x.PurchaseId, p.PurchaseNumber, x.SupplierId, x.Amount, x.Currency, x.Method, x.Reference, x.Notes, x.PaidAt, x.IsReversed, x.ReversedAt, x.ReversalReason, x.PaymentBatchId)).ToList(), p.InvoiceImageDataUrl, p.DueDate, p.ReplacesPurchaseId, p.ReplacedByPurchaseId); }
    private static BusinessExpenseDto MapExpense(BusinessExpense e) => new(e.Id, e.Category, e.Amount, e.Currency, e.Description, e.ExpenseDate, e.CreatedAt, e.ReceiptImageDataUrl);

    public Task<ApiResult<SupplierAccountPaymentResultDto>> RecordSupplierAccountPaymentAsync(
        Guid tenantId, Guid supplierId, string idempotencyKey, RecordSupplierAccountPaymentRequest request)
    {
        var requestHash = Hash(new { supplierId, request.Amount, request.Method, request.Reference, request.Notes, request.PaidAt });
        return AccountPaymentAllocator.AllocateSupplierPaymentAsync(
            db, tenantId, supplierId, idempotencyKey, requestHash, request, MapPurchase, _localizer);
    }

    public async Task<ApiResult<List<string>>> GetDistinctProductUnitsAsync(Guid tenantId)
    {
        var dbUnits = await db.Products.AsNoTracking()
            .Where(p => p.TenantId == tenantId && !string.IsNullOrWhiteSpace(p.Unit))
            .Select(p => p.Unit.Trim())
            .Distinct()
            .ToListAsync();

        var commonPresets = new[] { "item", "cái", "kg", "g", "box", "hộp", "bag", "bao", "túi", "bottle", "chai", "can", "lon", "pack", "gói", "m", "hour", "giờ", "set", "bộ" };

        var merged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in dbUnits) if (!string.IsNullOrWhiteSpace(u)) merged.Add(u);
        foreach (var p in commonPresets) merged.Add(p);

        return ApiResult<List<string>>.Ok(merged.OrderBy(u => u).ToList());
    }

    public async Task<ApiResult<List<string>>> GetDistinctProductCategoriesAsync(Guid tenantId)
    {
        var raw = await db.Products.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.Category != null && p.Category != "")
            .Select(p => p.Category!)
            .ToListAsync();

        var distinct = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in raw)
        {
            var trimmed = item.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed))
                distinct.Add(trimmed);
        }

        return ApiResult<List<string>>.Ok(distinct.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList());
    }

    public async Task<ApiResult<List<DashboardAttentionItemDto>>> GetDashboardAttentionItemsAsync(Guid tenantId)
    {
        var items = new List<DashboardAttentionItemDto>();
        var now = DateTime.UtcNow;
        var currency = await Currency(tenantId);

        // 1. Out of stock products (TrackInventory = true && StockQuantity <= 0)
        var outOfStockCount = await db.Products.AsNoTracking()
            .CountAsync(p => p.TenantId == tenantId && p.IsActive && p.TrackInventory && p.StockQuantity <= 0);

        if (outOfStockCount > 0)
        {
            var samples = await db.Products.AsNoTracking()
                .Where(p => p.TenantId == tenantId && p.IsActive && p.TrackInventory && p.StockQuantity <= 0)
                .OrderBy(p => p.StockQuantity)
                .Take(2)
                .Select(p => p.Name)
                .ToListAsync();
            var firstNames = string.Join(", ", samples);
            items.Add(new DashboardAttentionItemDto(
                Id: "attention_out_of_stock",
                Type: "out_of_stock",
                Severity: "urgent",
                Title: $"{outOfStockCount} {(outOfStockCount == 1 ? "product" : "products")} out of stock",
                Subtitle: $"Restock needed for {firstNames}{(outOfStockCount > 2 ? $" and {outOfStockCount - 2} more" : "")}.",
                Count: outOfStockCount,
                ActionLabel: "Restock items",
                ActionRoute: "/products?stock=out_of_stock",
                ActionKey: "out_of_stock"
            ));
        }

        // 2. Low stock products (TrackInventory = true && StockQuantity > 0 && StockQuantity <= (MinStockLevel ?? 5))
        var lowStockCount = await db.Products.AsNoTracking()
            .CountAsync(p => p.TenantId == tenantId && p.IsActive && p.TrackInventory && p.StockQuantity > 0 && p.StockQuantity <= (p.MinStockLevel ?? 5));

        if (lowStockCount > 0)
        {
            var lowStockSamples = await db.Products.AsNoTracking()
                .Where(p => p.TenantId == tenantId && p.IsActive && p.TrackInventory && p.StockQuantity > 0 && p.StockQuantity <= (p.MinStockLevel ?? 5))
                .Take(2)
                .Select(p => p.Name)
                .ToListAsync();
            var names = string.Join(", ", lowStockSamples);

            items.Add(new DashboardAttentionItemDto(
                Id: "attention_low_stock",
                Type: "low_stock",
                Severity: "warn",
                Title: $"{lowStockCount} {(lowStockCount == 1 ? "product" : "products")} running low",
                Subtitle: $"Low threshold reached: {names}{(lowStockCount > 2 ? $" and {lowStockCount - 2} others" : "")}.",
                Count: lowStockCount,
                ActionLabel: "Review stock",
                ActionRoute: "/products?stock=low_stock",
                ActionKey: "low_stock"
            ));
        }

        // 3. Pending AI actions (AiActions with PendingConfirmation and not expired)
        var pendingActions = await db.AiActions.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Status == AiActionStatuses.PendingConfirmation && a.ExpiresAt > now)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        if (pendingActions.Count > 0)
        {
            items.Add(new DashboardAttentionItemDto(
                Id: "attention_pending_ai_actions",
                Type: "pending_ai_actions",
                Severity: "warn",
                Title: $"{pendingActions.Count} AI {(pendingActions.Count == 1 ? "draft" : "drafts")} awaiting confirmation",
                Subtitle: "Review staged proposals before they are committed.",
                Count: pendingActions.Count,
                ActionLabel: "Review drafts",
                ActionRoute: "/agent",
                ActionKey: "pending_ai_actions"
            ));
        }

        // 4. Supplier bills due or overdue (Posted purchases with outstanding balance and DueDate <= now + 3 days)
        var cutoff = now.AddDays(3);
        var openPurchases = await db.Purchases.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.Status == PurchaseStatuses.Posted)
            .Include(p => p.Supplier)
            .Include(p => p.Payments)
            .ToListAsync();

        var unpaidPurchasesWithDue = openPurchases
            .Select(p => new
            {
                Purchase = p,
                Paid = Money(p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)),
                Balance = Money(p.TotalAmount - p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)),
                EffectiveDue = p.DueDate ?? (p.Supplier != null && p.Supplier.PaymentTermsDays.HasValue ? (DateTime?)p.PurchasedAt.AddDays(p.Supplier.PaymentTermsDays.Value) : null)
            })
            .Where(x => x.Balance > 0 && x.EffectiveDue.HasValue && x.EffectiveDue.Value <= cutoff)
            .OrderBy(x => x.EffectiveDue)
            .ToList();

        if (unpaidPurchasesWithDue.Count > 0)
        {
            var overdue = unpaidPurchasesWithDue.Where(x => x.EffectiveDue!.Value < now).ToList();
            var isOverdue = overdue.Count > 0;
            var targetList = isOverdue ? overdue : unpaidPurchasesWithDue;
            var totalUnpaid = targetList.Sum(x => x.Balance);
            var firstItem = targetList.First();

            items.Add(new DashboardAttentionItemDto(
                Id: "attention_supplier_bill_due",
                Type: "supplier_bill_due",
                Severity: isOverdue ? "urgent" : "warn",
                Title: isOverdue
                    ? $"{overdue.Count} supplier {(overdue.Count == 1 ? "bill" : "bills")} overdue"
                    : $"{unpaidPurchasesWithDue.Count} supplier {(unpaidPurchasesWithDue.Count == 1 ? "bill" : "bills")} due soon",
                Subtitle: $"Total {totalUnpaid:N0} {currency}. Nearest: {firstItem.Purchase.Supplier?.Name ?? "Supplier"} ({firstItem.Balance:N0} {currency}).",
                Count: targetList.Count,
                ActionLabel: "Pay supplier",
                ActionRoute: "/suppliers",
                ActionKey: "pay_supplier",
                Metadata: new { supplierId = firstItem.Purchase.SupplierId, supplierName = firstItem.Purchase.Supplier?.Name, amount = firstItem.Balance }
            ));
        }

        // 5. Customer overdue receivables (open sales older than 30 days)
        var openSales = await db.Sales.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted)
            .Include(s => s.Customer)
            .Include(s => s.Payments)
            .ToListAsync();

        var overdueCustomerSales = openSales
            .Select(s => new
            {
                Sale = s,
                Balance = Money(Math.Max(0m, s.TotalAmount - s.ReturnedAmount - s.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount))),
                IsOverdue = s.DueDate.HasValue ? s.DueDate.Value < now : (now - s.SoldAt).TotalDays >= 30
            })
            .Where(x => x.Balance > 0 && x.IsOverdue)
            .OrderByDescending(x => x.Balance)
            .ToList();

        if (overdueCustomerSales.Count > 0)
        {
            var top = overdueCustomerSales.First();
            var totalCustomerOverdue = overdueCustomerSales.Sum(x => x.Balance);
            items.Add(new DashboardAttentionItemDto(
                Id: "attention_customer_overdue",
                Type: "customer_overdue",
                Severity: "warn",
                Title: $"{overdueCustomerSales.Count} overdue {(overdueCustomerSales.Count == 1 ? "receivable" : "receivables")} (>30 days)",
                Subtitle: $"Total {totalCustomerOverdue:N0} {currency}. Top debtor: {top.Sale.Customer?.Name ?? "Customer"} ({top.Balance:N0} {currency}).",
                Count: overdueCustomerSales.Count,
                ActionLabel: "View receivables",
                ActionRoute: "/customers",
                ActionKey: "customer_overdue"
            ));
        }

        // 6. Unusual activity (e.g. sale today > 3x trailing 30-day average)
        var thirtyDaysAgo = now.AddDays(-30);
        var pastSales = await db.Sales.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted && s.SoldAt >= thirtyDaysAgo && s.SoldAt < now.Date)
            .Select(s => s.TotalAmount)
            .ToListAsync();

        if (pastSales.Count >= 5)
        {
            var avgSale = pastSales.Average();
            var todayBigSale = await db.Sales.AsNoTracking()
                .Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted && s.SoldAt >= now.Date && s.TotalAmount >= avgSale * 3m && s.TotalAmount > 0)
                .OrderByDescending(s => s.TotalAmount)
                .Include(s => s.Customer)
                .FirstOrDefaultAsync();

            if (todayBigSale != null)
            {
                items.Add(new DashboardAttentionItemDto(
                    Id: "attention_unusual_activity",
                    Type: "unusual_activity",
                    Severity: "info",
                    Title: "High-value sale recorded today",
                    Subtitle: $"{todayBigSale.SaleNumber} to {todayBigSale.Customer?.Name ?? "Customer"} ({todayBigSale.TotalAmount:N0} {currency}) is over 3x your daily average.",
                    Count: 1,
                    ActionLabel: "View sale",
                    ActionRoute: "/sales",
                    ActionKey: "unusual_activity"
                ));
            }
        }

        // 7. Recurring expenses due
        var dueRecurringTemplates = await db.RecurringExpenseTemplates.AsNoTracking()
            .Where(t => t.TenantId == tenantId && t.IsActive && t.NextDueDate <= now)
            .ToListAsync();
        if (dueRecurringTemplates.Count > 0)
        {
            var firstDue = dueRecurringTemplates.First();
            items.Add(new DashboardAttentionItemDto(
                Id: "attention_recurring_expense_due",
                Type: "recurring_expense_due",
                Severity: "warn",
                Title: $"{dueRecurringTemplates.Count} recurring expense{(dueRecurringTemplates.Count == 1 ? "" : "s")} due",
                Subtitle: $"Upcoming: {firstDue.Category} ({firstDue.Amount:N0} {currency}). Generate or confirm drafts.",
                Count: dueRecurringTemplates.Count,
                ActionLabel: "Review recurring",
                ActionRoute: "/expenses?tab=recurring",
                ActionKey: "recurring_expense_due"
            ));
        }

        return ApiResult<List<DashboardAttentionItemDto>>.Ok(items);
    }

    public async Task<ApiResult<List<DashboardInsightDto>>> GetDashboardInsightsAsync(Guid tenantId)
    {
        var insights = new List<DashboardInsightDto>();
        var now = DateTime.UtcNow;
        var currency = await Currency(tenantId);

        // 1. Week-over-week sales change
        var diff = (7 + (int)now.DayOfWeek - (int)DayOfWeek.Monday) % 7;
        var thisWeekStart = now.Date.AddDays(-diff);
        var lastWeekStart = thisWeekStart.AddDays(-7);
        var lastWeekEnd = thisWeekStart;

        var thisWeekSales = await db.Sales.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted && s.SoldAt >= thisWeekStart)
            .SumAsync(s => (decimal?)(s.TotalAmount > s.ReturnedAmount ? s.TotalAmount - s.ReturnedAmount : 0m)) ?? 0m;

        var lastWeekSales = await db.Sales.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted && s.SoldAt >= lastWeekStart && s.SoldAt < lastWeekEnd)
            .SumAsync(s => (decimal?)(s.TotalAmount > s.ReturnedAmount ? s.TotalAmount - s.ReturnedAmount : 0m)) ?? 0m;

        if (thisWeekSales > 0 || lastWeekSales > 0)
        {
            if (lastWeekSales > 0)
            {
                var delta = ((thisWeekSales - lastWeekSales) / lastWeekSales) * 100m;
                var trend = delta >= 0 ? "up" : "down";
                var sign = delta >= 0 ? "+" : "";
                insights.Add(new DashboardInsightDto(
                    Id: "insight_sales_trend",
                    Type: "sales_trend",
                    Headline: $"Sales are {sign}{delta:F1}% compared to last week",
                    Detail: $"Recorded {thisWeekSales:N0} {currency} this week vs. {lastWeekSales:N0} {currency} last week.",
                    Trend: trend,
                    MetricValue: Math.Round(delta, 1)
                ));
            }
            else
            {
                insights.Add(new DashboardInsightDto(
                    Id: "insight_sales_trend",
                    Type: "sales_trend",
                    Headline: $"This week's sales: {thisWeekSales:N0} {currency}",
                    Detail: "No recorded sales during the previous week to compare.",
                    Trend: "neutral",
                    MetricValue: thisWeekSales
                ));
            }
        }

        // 2. Fast-moving product in the last 7 days
        var sevenDaysAgo = now.AddDays(-7);
        var topProduct = await db.SaleItems.AsNoTracking()
            .Where(si => si.TenantId == tenantId && si.Sale != null && si.Sale.Status == SaleStatuses.Posted && si.Sale.SoldAt >= sevenDaysAgo)
            .GroupBy(si => new { si.ProductId, si.ProductName, si.Unit })
            .Select(g => new { g.Key.ProductId, g.Key.ProductName, g.Key.Unit, TotalQuantity = g.Sum(x => x.Quantity), TotalRevenue = g.Sum(x => x.LineTotal) })
            .OrderByDescending(x => x.TotalQuantity)
            .FirstOrDefaultAsync();

        if (topProduct != null && topProduct.TotalQuantity > 0)
        {
            insights.Add(new DashboardInsightDto(
                Id: "insight_top_mover",
                Type: "top_mover",
                Headline: $"Top seller: {topProduct.ProductName}",
                Detail: $"{topProduct.TotalQuantity:N0} {topProduct.Unit} sold in the last 7 days generating {topProduct.TotalRevenue:N0} {currency}.",
                Trend: "up",
                MetricValue: topProduct.TotalQuantity
            ));
        }

        // 3. Projected cash shortfall or health check (Cash collected this week vs. bills due in 7 days)
        var sevenDaysForward = now.AddDays(7);
        var upcomingPurchases = await db.Purchases.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.Status == PurchaseStatuses.Posted)
            .Include(p => p.Payments)
            .ToListAsync();

        var upcomingBillsTotal = upcomingPurchases
            .Where(p => (p.DueDate.HasValue && p.DueDate.Value <= sevenDaysForward) || (!p.DueDate.HasValue && p.PurchasedAt >= sevenDaysAgo))
            .Sum(p => Money(p.TotalAmount - p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)));

        if (upcomingBillsTotal > 0)
        {
            insights.Add(new DashboardInsightDto(
                Id: "insight_cash_flow",
                Type: "cash_flow",
                Headline: $"{upcomingBillsTotal:N0} {currency} in supplier payables due within 7 days",
                Detail: "Plan receivables collection to maintain positive operating cash flow.",
                Trend: "neutral",
                MetricValue: upcomingBillsTotal
            ));
        }

        return ApiResult<List<DashboardInsightDto>>.Ok(insights);
    }

    public async Task<ApiResult<List<RecurringExpenseTemplateDto>>> GetRecurringExpenseTemplatesAsync(Guid tenantId, CancellationToken ct = default)
    {
        var templates = await db.RecurringExpenseTemplates.AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .OrderBy(t => t.NextDueDate)
            .ToListAsync(ct);

        return ApiResult<List<RecurringExpenseTemplateDto>>.Ok(templates.Select(MapRecurringTemplate).ToList());
    }

    public async Task<ApiResult<RecurringExpenseTemplateDto>> CreateRecurringExpenseTemplateAsync(
        Guid tenantId, Guid userId, CreateRecurringExpenseTemplateRequest request, CancellationToken ct = default)
    {
        if (request.Amount <= 0)
            return ApiResult<RecurringExpenseTemplateDto>.Validation(L("error.expense_positive"), "expense_amount_invalid");
        if (string.IsNullOrWhiteSpace(request.Category))
            return ApiResult<RecurringExpenseTemplateDto>.Validation(L("error.expense_category_required"), "expense_category_required");

        var validFrequencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "daily", "weekly", "monthly", "quarterly", "yearly" };
        var frequency = request.Frequency.Trim().ToLowerInvariant();
        if (!validFrequencies.Contains(frequency))
            return ApiResult<RecurringExpenseTemplateDto>.Validation(L("error.recurring_frequency_invalid"), "recurring_frequency_invalid");

        var currency = !string.IsNullOrWhiteSpace(request.Currency) ? request.Currency.Trim().ToUpperInvariant() : await Currency(tenantId);
        if (!HasValidMonetaryScale(request.Amount, currency))
            return ApiResult<RecurringExpenseTemplateDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.expense_amount_vnd_invalid" : "error.expense_amount_invalid"),
                "expense_amount_invalid");

        var template = new RecurringExpenseTemplate
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Category = request.Category.Trim(),
            Amount = RoundMoney(request.Amount, currency),
            Currency = currency,
            Description = Clean(request.Description),
            Frequency = frequency,
            NextDueDate = request.NextDueDate,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        db.RecurringExpenseTemplates.Add(template);
        await db.SaveChangesAsync(ct);

        return ApiResult<RecurringExpenseTemplateDto>.Ok(MapRecurringTemplate(template));
    }

    public async Task<ApiResult<RecurringExpenseTemplateDto>> UpdateRecurringExpenseTemplateAsync(
        Guid tenantId, Guid templateId, UpdateRecurringExpenseTemplateRequest request, CancellationToken ct = default)
    {
        var template = await db.RecurringExpenseTemplates.FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == templateId, ct);
        if (template == null)
            return ApiResult<RecurringExpenseTemplateDto>.NotFound(L("error.recurring_expense_not_found"));

        if (request.Amount.HasValue)
        {
            if (request.Amount.Value <= 0 || !HasValidMonetaryScale(request.Amount.Value, template.Currency))
                return ApiResult<RecurringExpenseTemplateDto>.Validation(
                    L(IsZeroDecimalCurrency(template.Currency) ? "error.expense_amount_vnd_invalid" : "error.expense_amount_invalid"),
                    "expense_amount_invalid");
            template.Amount = RoundMoney(request.Amount.Value, template.Currency);
        }

        if (!string.IsNullOrWhiteSpace(request.Category))
            template.Category = request.Category.Trim();

        if (!string.IsNullOrWhiteSpace(request.Frequency))
        {
            var validFrequencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "daily", "weekly", "monthly", "quarterly", "yearly" };
            var freq = request.Frequency.Trim().ToLowerInvariant();
            if (!validFrequencies.Contains(freq))
                return ApiResult<RecurringExpenseTemplateDto>.Validation(L("error.recurring_frequency_invalid"), "recurring_frequency_invalid");
            template.Frequency = freq;
        }

        if (request.NextDueDate.HasValue)
            template.NextDueDate = request.NextDueDate.Value;

        if (request.Description != null)
            template.Description = Clean(request.Description);

        if (request.IsActive.HasValue)
            template.IsActive = request.IsActive.Value;

        template.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return ApiResult<RecurringExpenseTemplateDto>.Ok(MapRecurringTemplate(template));
    }

    public async Task<ApiResult<bool>> DeleteRecurringExpenseTemplateAsync(Guid tenantId, Guid templateId, CancellationToken ct = default)
    {
        var template = await db.RecurringExpenseTemplates.FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == templateId, ct);
        if (template == null)
            return ApiResult<bool>.NotFound(L("error.recurring_expense_not_found"));

        db.RecurringExpenseTemplates.Remove(template);
        await db.SaveChangesAsync(ct);
        return ApiResult<bool>.Ok(true);
    }

    public async Task<ApiResult<ProcessRecurringExpensesResultDto>> ProcessDueRecurringExpensesAsync(
        Guid tenantId, Guid userId, CancellationToken ct = default)
    {
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var now = DateTime.UtcNow;
        var dueTemplates = await db.RecurringExpenseTemplates
            .Where(t => t.TenantId == tenantId && t.IsActive && t.NextDueDate <= now)
            .ToListAsync(ct);

        var createdActionIds = new List<Guid>();

        foreach (var template in dueTemplates)
        {
            var idempotencyKey = $"recurring-{template.Id}-{template.NextDueDate:yyyyMMdd}";

            var existingAction = await db.AiActions
                .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.IdempotencyKey == idempotencyKey, ct);

            if (existingAction == null)
            {
                var payloadObj = new
                {
                    Amount = template.Amount,
                    Category = template.Category,
                    Description = string.IsNullOrWhiteSpace(template.Description)
                        ? $"[Recurring] {template.Category}"
                        : $"[Recurring] {template.Description}"
                };

                var action = new AiAction
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    UserId = userId,
                    Intent = "expense",
                    RiskLevel = "Financial",
                    Status = AiActionStatuses.PendingConfirmation,
                    RequiresConfirmation = true,
                    SourceText = $"Recurring expense: {template.Category} - {template.Description ?? template.Category}",
                    PayloadJson = JsonSerializer.Serialize(payloadObj),
                    IdempotencyKey = idempotencyKey,
                    CreatedAt = now,
                    ExpiresAt = now.AddDays(7)
                };

                db.AiActions.Add(action);
                createdActionIds.Add(action.Id);
            }

            // Advance NextDueDate
            template.NextDueDate = template.Frequency.ToLowerInvariant() switch
            {
                "daily" => template.NextDueDate.AddDays(1),
                "weekly" => template.NextDueDate.AddDays(7),
                "monthly" => template.NextDueDate.AddMonths(1),
                "quarterly" => template.NextDueDate.AddMonths(3),
                "yearly" => template.NextDueDate.AddYears(1),
                _ => template.NextDueDate.AddMonths(1)
            };

            while (template.NextDueDate <= now)
            {
                template.NextDueDate = template.Frequency.ToLowerInvariant() switch
                {
                    "daily" => template.NextDueDate.AddDays(1),
                    "weekly" => template.NextDueDate.AddDays(7),
                    "monthly" => template.NextDueDate.AddMonths(1),
                    "quarterly" => template.NextDueDate.AddMonths(3),
                    "yearly" => template.NextDueDate.AddYears(1),
                    _ => template.NextDueDate.AddMonths(1)
                };
            }

            template.LastGeneratedAt = now;
            template.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        if (write != null) await write.CommitAsync();

        return ApiResult<ProcessRecurringExpensesResultDto>.Ok(new(
            ProcessedCount: dueTemplates.Count,
            DraftsCreatedCount: createdActionIds.Count,
            CreatedActionIds: createdActionIds
        ));
    }

    public async Task<ApiResult<ProductSmartDefaultsDto>> GetProductSmartDefaultsAsync(
        Guid tenantId, Guid productId, Guid? supplierId = null, CancellationToken ct = default)
    {
        var product = await db.Products.AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == productId, ct);

        if (product == null)
            return ApiResult<ProductSmartDefaultsDto>.NotFound(L("error.product_not_found"));

        decimal? lastCost = null;

        if (supplierId.HasValue)
        {
            var item = await db.PurchaseItems.AsNoTracking()
                .Include(pi => pi.Purchase)
                .Where(pi => pi.TenantId == tenantId && pi.ProductId == productId && pi.Purchase.SupplierId == supplierId.Value && pi.Purchase.Status != PurchaseStatuses.Voided)
                .OrderByDescending(pi => pi.Purchase.PurchasedAt)
                .FirstOrDefaultAsync(ct);

            if (item != null)
                lastCost = item.UnitCost;
        }

        if (!lastCost.HasValue)
        {
            var lastGeneralItem = await db.PurchaseItems.AsNoTracking()
                .Include(pi => pi.Purchase)
                .Where(pi => pi.TenantId == tenantId && pi.ProductId == productId && pi.Purchase.Status != PurchaseStatuses.Voided)
                .OrderByDescending(pi => pi.Purchase.PurchasedAt)
                .FirstOrDefaultAsync(ct);

            if (lastGeneralItem != null)
                lastCost = lastGeneralItem.UnitCost;
            else if (product.CostPrice > 0)
                lastCost = product.CostPrice;
        }

        var usualSupplierGroup = await db.PurchaseItems.AsNoTracking()
            .Include(pi => pi.Purchase)
            .Where(pi => pi.TenantId == tenantId && pi.ProductId == productId && pi.Purchase.Status != PurchaseStatuses.Voided)
            .GroupBy(pi => pi.Purchase.SupplierId)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefaultAsync(ct);

        Guid? usualSupplierId = usualSupplierGroup != Guid.Empty ? usualSupplierGroup : null;
        string? usualSupplierName = null;
        if (usualSupplierId.HasValue)
        {
            var sup = await db.Suppliers.AsNoTracking()
                .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == usualSupplierId.Value, ct);
            usualSupplierName = sup?.Name;
        }

        return ApiResult<ProductSmartDefaultsDto>.Ok(new(
            ProductId: product.Id,
            UsualSupplierId: usualSupplierId,
            UsualSupplierName: usualSupplierName,
            LastUnitCost: lastCost,
            DefaultPrice: product.DefaultPrice,
            Unit: product.Unit
        ));
    }

    public async Task<ApiResult<SupplierSmartDefaultsDto>> GetSupplierSmartDefaultsAsync(
        Guid tenantId, Guid supplierId, CancellationToken ct = default)
    {
        var supplier = await db.Suppliers.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == supplierId, ct);

        if (supplier == null)
            return ApiResult<SupplierSmartDefaultsDto>.NotFound(L("error.supplier_not_found"));

        var usualMethod = await db.PurchasePayments.AsNoTracking()
            .Where(pp => pp.TenantId == tenantId && pp.SupplierId == supplierId && !pp.IsReversed)
            .GroupBy(pp => pp.Method)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefaultAsync(ct);

        var terms = supplier.PaymentTermsDays ?? 0;
        var defaultDueDate = DateTime.UtcNow.Date.AddDays(terms);

        return ApiResult<SupplierSmartDefaultsDto>.Ok(new(
            SupplierId: supplier.Id,
            PaymentTermsDays: supplier.PaymentTermsDays,
            UsualPaymentMethod: usualMethod ?? "Cash",
            DefaultDueDate: defaultDueDate
        ));
    }

    private static RecurringExpenseTemplateDto MapRecurringTemplate(RecurringExpenseTemplate t) => new(
        t.Id,
        t.Category,
        t.Amount,
        t.Currency,
        t.Description,
        t.Frequency,
        t.NextDueDate,
        t.IsActive,
        t.LastGeneratedAt,
        t.CreatedAt,
        t.UpdatedAt
    );

    public async Task<ApiResult<SearchResultDto>> OmniSearchAsync(
        Guid tenantId,
        string? query,
        int limitPerCategory = 6,
        CancellationToken ct = default)
    {
        var clean = query?.Trim();
        if (string.IsNullOrWhiteSpace(clean))
        {
            return ApiResult<SearchResultDto>.Ok(new SearchResultDto(
                Query: string.Empty,
                Customers: new List<SearchCustomerDto>(),
                Products: new List<SearchProductDto>(),
                Sales: new List<SearchSaleDto>(),
                Purchases: new List<SearchPurchaseDto>()
            ));
        }

        var term = clean.ToLowerInvariant();
        var limit = Math.Clamp(limitPerCategory, 1, 20);

        // 1. Search Customers (name, phone, email) with debt calculation
        var customerRows = await db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId &&
                (c.Name.ToLower().Contains(term) ||
                 (c.Phone != null && c.Phone.ToLower().Contains(term)) ||
                 (c.Email != null && c.Email.ToLower().Contains(term))))
            .Include(c => c.Sales).ThenInclude(s => s.Payments)
            .OrderBy(c => c.Name)
            .Take(limit)
            .ToListAsync(ct);

        var customers = customerRows.Select(c => {
            var sales = c.Sales.Where(s => s.Status == SaleStatuses.Posted).ToList();
            var total = Money(sales.Sum(s => Math.Max(0m, s.TotalAmount - s.ReturnedAmount)));
            var paid = Money(sales.SelectMany(s => s.Payments).Where(p => !p.IsReversed).Sum(p => p.Amount));
            var debt = Money(Math.Max(0m, total - paid));
            return new SearchCustomerDto(c.Id, c.Name, c.Phone, c.Email, debt, c.Status);
        }).ToList();

        // 2. Search Products (name, SKU)
        var productRows = await db.Products.AsNoTracking()
            .Where(p => p.TenantId == tenantId &&
                (p.Name.ToLower().Contains(term) ||
                 (p.Sku != null && p.Sku.ToLower().Contains(term))))
            .OrderBy(p => p.Name)
            .Take(limit)
            .Select(p => new SearchProductDto(
                p.Id,
                p.Name,
                p.Sku,
                p.DefaultPrice,
                p.StockQuantity,
                p.Unit,
                p.TrackInventory,
                p.IsActive
            ))
            .ToListAsync(ct);

        // 3. Search Sales (invoice number, customer name)
        var saleRows = await db.Sales.AsNoTracking()
            .Where(s => s.TenantId == tenantId &&
                (s.SaleNumber.ToLower().Contains(term) ||
                 (s.Customer != null && s.Customer.Name.ToLower().Contains(term))))
            .Include(s => s.Customer)
            .Include(s => s.Payments)
            .OrderByDescending(s => s.CreatedAt)
            .Take(limit)
            .ToListAsync(ct);

        var sales = saleRows.Select(s => {
            var paid = Money(s.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount));
            return new SearchSaleDto(s.Id, s.SaleNumber, s.Customer?.Name, s.TotalAmount, paid, s.Status, s.CreatedAt);
        }).ToList();

        // 4. Search Purchases (PO number, supplier name)
        var purchaseRows = await db.Purchases.AsNoTracking()
            .Where(p => p.TenantId == tenantId &&
                (p.PurchaseNumber.ToLower().Contains(term) ||
                 (p.Supplier != null && p.Supplier.Name.ToLower().Contains(term))))
            .Include(p => p.Supplier)
            .Include(p => p.Payments)
            .OrderByDescending(p => p.CreatedAt)
            .Take(limit)
            .ToListAsync(ct);

        var purchases = purchaseRows.Select(p => {
            var paid = Money(p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount));
            return new SearchPurchaseDto(p.Id, p.PurchaseNumber, p.Supplier?.Name, p.TotalAmount, paid, p.Status, p.CreatedAt);
        }).ToList();

        return ApiResult<SearchResultDto>.Ok(new SearchResultDto(
            Query: clean,
            Customers: customers,
            Products: productRows,
            Sales: sales,
            Purchases: purchases
        ));
    }
}
