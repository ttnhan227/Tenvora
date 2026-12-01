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
    public async Task<ApiResult<List<SupplierDto>>> GetSuppliersAsync(Guid tenantId, string? search, string? status)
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
        var rows = await query.Include(s => s.Purchases).ThenInclude(p => p.Payments).OrderBy(s => s.Name).ToListAsync();
        return ApiResult<List<SupplierDto>>.Ok(rows.Select(s => MapSupplier(s, currency)).ToList());
    }

    public async Task<ApiResult<SupplierDetailDto>> GetSupplierAsync(Guid tenantId, Guid supplierId)
    {
        var supplier = await db.Suppliers.AsNoTracking().Where(s => s.TenantId == tenantId && s.Id == supplierId)
            .Include(s => s.Purchases).ThenInclude(p => p.Items)
            .Include(s => s.Purchases).ThenInclude(p => p.Payments).FirstOrDefaultAsync();
        if (supplier == null) return ApiResult<SupplierDetailDto>.Fail("Supplier not found.");
        var purchases = supplier.Purchases.OrderByDescending(p => p.PurchasedAt).Select(MapPurchase).ToList();
        return ApiResult<SupplierDetailDto>.Ok(new(MapSupplier(supplier, await Currency(tenantId)), purchases,
            purchases.SelectMany(p => p.Payments).OrderByDescending(p => p.PaidAt).ToList()));
    }

    public async Task<ApiResult<SupplierDto>> CreateSupplierAsync(Guid tenantId, CreateSupplierRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return ApiResult<SupplierDto>.Fail("Supplier name is required.");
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
        if (supplier == null) return ApiResult<SupplierDto>.Fail("Supplier not found.");
        if (string.IsNullOrWhiteSpace(request.Name)) return ApiResult<SupplierDto>.Fail("Supplier name is required.");
        if (request.Status is not ("Active" or "Archived")) return ApiResult<SupplierDto>.Fail("Choose Active or Archived.");
        supplier.Name = request.Name.Trim(); supplier.Phone = Clean(request.Phone);
        supplier.Email = Clean(request.Email)?.ToLowerInvariant(); supplier.Address = Clean(request.Address);
        supplier.Notes = Clean(request.Notes); supplier.Status = request.Status; supplier.PaymentTermsDays = request.PaymentTermsDays; supplier.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return ApiResult<SupplierDto>.Ok(MapSupplier(supplier, await Currency(tenantId)));
    }

    public async Task<ApiResult<RecordDeletionResultDto>> DeleteSupplierAsync(Guid tenantId, Guid supplierId)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == supplierId);
        if (supplier == null) return ApiResult<RecordDeletionResultDto>.Fail("Supplier not found.");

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

    public async Task<ApiResult<List<PurchaseDto>>> GetPurchasesAsync(Guid tenantId, string? search, Guid? supplierId, DateTime? from, DateTime? to)
    {
        var query = db.Purchases.AsNoTracking().Where(p => p.TenantId == tenantId)
            .Include(p => p.Supplier).Include(p => p.Items).Include(p => p.Payments).AsQueryable();
        if (supplierId.HasValue) query = query.Where(p => p.SupplierId == supplierId);
        if (from.HasValue) query = query.Where(p => p.PurchasedAt >= Utc(from.Value));
        if (to.HasValue) query = query.Where(p => p.PurchasedAt < Utc(to.Value.Date.AddDays(1)));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p => p.PurchaseNumber.ToLower().Contains(term) ||
                (p.Supplier != null && p.Supplier.Name.ToLower().Contains(term)) ||
                p.Items.Any(i => i.Description.ToLower().Contains(term)));
        }
        return ApiResult<List<PurchaseDto>>.Ok((await query.OrderByDescending(p => p.PurchasedAt).ToListAsync()).Select(MapPurchase).ToList());
    }

    public async Task<ApiResult<PurchaseDto>> GetPurchaseAsync(Guid tenantId, Guid purchaseId)
    {
        var purchase = await FindPurchase(tenantId, purchaseId, true);
        return purchase == null
            ? ApiResult<PurchaseDto>.Fail("Purchase not found.")
            : ApiResult<PurchaseDto>.Ok(MapPurchase(purchase));
    }

    public async Task<ApiResult<PurchaseDto>> CreatePurchaseAsync(Guid tenantId, string idempotencyKey, CreatePurchaseRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<PurchaseDto>.Fail(keyError);
        if (request.Items == null || request.Items.Count == 0) return ApiResult<PurchaseDto>.Fail("Add at least one purchase item.");
        var productItems = request.Items.Where(i => i.ProductId.HasValue).ToList();
        if (productItems.Select(i => i.ProductId!.Value).Distinct().Count() != productItems.Count)
            return ApiResult<PurchaseDto>.Fail("Add each product only once per purchase.");
        var invoiceImage = NormalizeImageUrl(request.InvoiceImageDataUrl, tenantId, out var invoiceImageError);
        if (invoiceImageError != null) return ApiResult<PurchaseDto>.Fail(invoiceImageError);
        var requestHash = Hash(request);
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var existing = await db.Purchases.AsNoTracking().FirstOrDefaultAsync(p => p.TenantId == tenantId && p.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash) return ApiResult<PurchaseDto>.Fail("This idempotency key was already used for a different purchase.");
            var replay = await FindPurchase(tenantId, existing.Id, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<PurchaseDto>.Ok(MapPurchase(replay!));
        }
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == request.SupplierId && s.Status == "Active");
        if (supplier == null) return ApiResult<PurchaseDto>.Fail("Choose an active supplier in this business.");
        var productIds = request.Items.Where(i => i.ProductId.HasValue).Select(i => i.ProductId!.Value).Distinct().ToList();
        var products = await db.Products.Where(p => p.TenantId == tenantId && productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        if (products.Count != productIds.Count) return ApiResult<PurchaseDto>.Fail("One or more selected products are unavailable in this business.");
        var purchasedAt = Utc(request.PurchasedAt ?? DateTime.UtcNow);
        var dayStart = purchasedAt.Date;
        var next = await db.Purchases.CountAsync(p => p.TenantId == tenantId && p.PurchasedAt >= dayStart && p.PurchasedAt < dayStart.AddDays(1)) + 1;
        var dueDate = request.DueDate ?? (supplier.PaymentTermsDays.HasValue ? purchasedAt.AddDays(supplier.PaymentTermsDays.Value) : (DateTime?)null);
        var purchase = new Purchase { Id = Guid.NewGuid(), TenantId = tenantId, SupplierId = supplier.Id,
            PurchaseNumber = $"PUR-{purchasedAt:yyyyMMdd}-{next:D4}", Currency = await Currency(tenantId), Status = "Posted",
            Notes = Clean(request.Notes), InvoiceImageDataUrl = invoiceImage, IdempotencyKey = idempotencyKey, RequestHash = requestHash,
            DueDate = dueDate,
            PurchasedAt = purchasedAt, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, Supplier = supplier };
        foreach (var requested in request.Items)
        {
            if (string.IsNullOrWhiteSpace(requested.Description) || string.IsNullOrWhiteSpace(requested.Unit))
                return ApiResult<PurchaseDto>.Fail("Every purchase line needs a description and unit.");
            if (requested.Quantity <= 0 || requested.UnitCost < 0 || Scale(requested.Quantity) > 4 || Scale(requested.UnitCost) > 4)
                return ApiResult<PurchaseDto>.Fail("Purchase quantities must be positive and costs non-negative, with at most four decimal places.");
            if (requested.ProductId.HasValue && products.TryGetValue(requested.ProductId.Value, out var prod))
            {
                if (prod.TrackInventory)
                {
                    prod.StockQuantity = Money(prod.StockQuantity + requested.Quantity);
                }
                if (requested.UnitCost > 0)
                {
                    prod.CostPrice = Money(requested.UnitCost);
                }
                prod.UpdatedAt = DateTime.UtcNow;
            }
            purchase.Items.Add(new PurchaseItem { Id = Guid.NewGuid(), TenantId = tenantId, PurchaseId = purchase.Id,
                ProductId = requested.ProductId, Product = requested.ProductId.HasValue ? products[requested.ProductId.Value] : null,
                Description = requested.Description.Trim(), Unit = requested.Unit.Trim(), Quantity = requested.Quantity,
                UnitCost = Money(requested.UnitCost), LineTotal = Money(requested.Quantity * requested.UnitCost) });
        }
        purchase.TotalAmount = Money(purchase.Items.Sum(i => i.LineTotal));
        if (purchase.TotalAmount <= 0) return ApiResult<PurchaseDto>.Fail("Purchase total must be greater than zero.");
        if (request.PaymentAmount < 0 || request.PaymentAmount > purchase.TotalAmount || Scale(request.PaymentAmount) > 4)
            return ApiResult<PurchaseDto>.Fail("Initial payment cannot be negative or exceed the purchase total.");
        if (request.PaymentAmount > 0) purchase.Payments.Add(new PurchasePayment { Id = Guid.NewGuid(), TenantId = tenantId,
            PurchaseId = purchase.Id, SupplierId = supplier.Id, Amount = Money(request.PaymentAmount), Currency = purchase.Currency,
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
        if (keyError != null) return ApiResult<PurchaseDto>.Fail(keyError);
        var requestHash = Hash(new { purchaseId, request.Amount, request.Method, request.Reference, request.Notes, request.PaidAt });
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var existing = await db.PurchasePayments.AsNoTracking().FirstOrDefaultAsync(p => p.TenantId == tenantId && p.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash) return ApiResult<PurchaseDto>.Fail("This idempotency key was already used for a different supplier payment.");
            var replay = await FindPurchase(tenantId, existing.PurchaseId, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<PurchaseDto>.Ok(MapPurchase(replay!));
        }
        var purchase = await FindPurchase(tenantId, purchaseId, false);
        if (purchase == null) return ApiResult<PurchaseDto>.Fail("Purchase not found.");
        if (purchase.Status != "Posted") return ApiResult<PurchaseDto>.Fail("This purchase cannot receive payments.");
        var activePayments = purchase.Payments.Where(p => !p.IsReversed).ToList();
        var remaining = Money(purchase.TotalAmount - activePayments.Sum(p => p.Amount));
        if (request.Amount <= 0 || request.Amount > remaining || Scale(request.Amount) > 4)
            return ApiResult<PurchaseDto>.Fail("Payment must be positive, may have at most four decimal places, and cannot exceed the outstanding balance.");
        var payment = new PurchasePayment { Id = Guid.NewGuid(), TenantId = tenantId, PurchaseId = purchase.Id,
            SupplierId = purchase.SupplierId, Amount = Money(request.Amount), Currency = purchase.Currency,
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
        if (purchase == null) return ApiResult<PurchaseDto>.Fail("Purchase not found.");
        var payment = purchase.Payments.FirstOrDefault(p => p.Id == paymentId);
        if (payment == null) return ApiResult<PurchaseDto>.Fail("Supplier payment not found on this purchase.");
        if (payment.IsReversed) return ApiResult<PurchaseDto>.Fail("This payment has already been reversed.");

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
        if (purchase == null) return ApiResult<PurchaseDto>.Fail("Purchase not found.");
        if (purchase.Status == "Voided") return ApiResult<PurchaseDto>.Ok(MapPurchase(purchase));

        var activePayments = purchase.Payments.Where(p => !p.IsReversed).ToList();
        if (activePayments.Count > 0)
        {
            if (request == null || !request.ReversePayments)
                return ApiResult<PurchaseDto>.Fail("A purchase with active payments cannot be voided. Reverse the payments first, or confirm void with payment reversal.");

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
                    return ApiResult<PurchaseDto>.Fail($"Cannot void purchase: Product '{prod.Name}' has only {prod.StockQuantity:0.####} in stock, but {totalQuantity:0.####} were received in this purchase. Some items have already been sold. Adjust sales or stock before voiding this purchase.");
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

        purchase.Status = "Voided";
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
        if (keyError != null) return ApiResult<BusinessExpenseDto>.Fail(keyError);
        var category = request.Category?.Trim();
        if (string.IsNullOrWhiteSpace(category)) return ApiResult<BusinessExpenseDto>.Fail("Expense category is required.");
        if (request.Amount <= 0 || Scale(request.Amount) > 4) return ApiResult<BusinessExpenseDto>.Fail("Expense amount must be positive with at most four decimal places.");
        var receiptImage = NormalizeImageUrl(request.ReceiptImageDataUrl, tenantId, out var receiptImageError);
        if (receiptImageError != null) return ApiResult<BusinessExpenseDto>.Fail(receiptImageError);
        var hash = Hash(request);
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var existing = await db.BusinessExpenses.AsNoTracking().FirstOrDefaultAsync(e => e.TenantId == tenantId && e.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != hash) return ApiResult<BusinessExpenseDto>.Fail("This idempotency key was already used for a different expense.");
            if (write != null) await write.CommitAsync();
            return ApiResult<BusinessExpenseDto>.Ok(MapExpense(existing));
        }
        var date = Utc(request.ExpenseDate ?? DateTime.UtcNow);
        if (date > DateTime.UtcNow.AddDays(1)) return ApiResult<BusinessExpenseDto>.Fail("Expense date cannot be in the future.");
        var expense = new BusinessExpense { Id = Guid.NewGuid(), TenantId = tenantId, Category = category,
            Amount = Money(request.Amount), Currency = await Currency(tenantId), Description = Clean(request.Description), ReceiptImageDataUrl = receiptImage,
            IdempotencyKey = idempotencyKey, RequestHash = hash, ExpenseDate = date, CreatedAt = DateTime.UtcNow };
        db.BusinessExpenses.Add(expense); await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<BusinessExpenseDto>.Ok(MapExpense(expense));
    }

    public async Task<ApiResult<BusinessExpenseDto>> UpdateBusinessExpenseAsync(Guid tenantId, Guid expenseId, UpdateBusinessExpenseRequest request)
    {
        var category = request.Category?.Trim();
        if (string.IsNullOrWhiteSpace(category)) return ApiResult<BusinessExpenseDto>.Fail("Expense category is required.");
        if (request.Amount <= 0 || Scale(request.Amount) > 4) return ApiResult<BusinessExpenseDto>.Fail("Expense amount must be positive with at most four decimal places.");
        var receiptImage = NormalizeImageUrl(request.ReceiptImageDataUrl, tenantId, out var receiptImageError);
        if (receiptImageError != null) return ApiResult<BusinessExpenseDto>.Fail(receiptImageError);

        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var expense = await db.BusinessExpenses.FirstOrDefaultAsync(e => e.TenantId == tenantId && e.Id == expenseId);
        if (expense == null) return ApiResult<BusinessExpenseDto>.Fail("Expense not found.");
        var date = Utc(request.ExpenseDate ?? expense.ExpenseDate);
        if (date > DateTime.UtcNow.AddDays(1)) return ApiResult<BusinessExpenseDto>.Fail("Expense date cannot be in the future.");

        expense.Category = category;
        expense.Amount = Money(request.Amount);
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
        if (expense == null) return ApiResult.Fail("Expense not found.");

        db.BusinessExpenses.Remove(expense);
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();

        return ApiResult.Ok();
    }

    public async Task<ApiResult<BusinessDashboardDto>> GetDashboardAsync(Guid tenantId, string? period = "today", DateTime? from = null, DateTime? to = null)
    {
        var now = DateTime.UtcNow;
        var todayStart = now.Date;
        var todayEnd = todayStart.AddDays(1);
        var normalizedPeriod = (period ?? "today").Trim().ToLowerInvariant();

        DateTime periodStart;
        DateTime periodEnd = todayEnd;

        if (from.HasValue)
        {
            periodStart = Utc(from.Value);
            periodEnd = to.HasValue ? Utc(to.Value.Date.AddDays(1)) : todayEnd;
            normalizedPeriod = "custom";
        }
        else
        {
            switch (normalizedPeriod)
            {
                case "week":
                    var diff = (7 + (int)now.DayOfWeek - (int)DayOfWeek.Monday) % 7;
                    periodStart = todayStart.AddDays(-diff);
                    periodEnd = todayEnd;
                    break;
                case "month":
                    periodStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                    periodEnd = todayEnd;
                    break;
                case "year":
                    periodStart = new DateTime(now.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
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

        var currency = await Currency(tenantId);
        var sales = await db.Sales.AsNoTracking().Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted)
            .Include(s => s.Customer).Include(s => s.Items).Include(s => s.Payments).ToListAsync();
        var purchases = await db.Purchases.AsNoTracking().Where(p => p.TenantId == tenantId && p.Status == "Posted")
            .Include(p => p.Supplier).Include(p => p.Payments).ToListAsync();
        var expenses = await db.BusinessExpenses.AsNoTracking().Where(e => e.TenantId == tenantId).ToListAsync();

        var customers = sales.GroupBy(s => s.CustomerId).Select(g => new { Customer = g.First().Customer!, Sales = g.ToList() })
            .Select(x => MapDashboardCustomer(x.Customer, x.Sales, currency)).Where(c => c.OutstandingBalance > 0)
            .OrderByDescending(c => c.OutstandingBalance).Take(5).ToList();
        var suppliers = purchases.GroupBy(p => p.SupplierId).Select(g => new { Supplier = g.First().Supplier!, Purchases = g.ToList() })
            .Select(x => MapDashboardSupplier(x.Supplier, x.Purchases, currency)).Where(s => s.OutstandingBalance > 0)
            .OrderByDescending(s => s.OutstandingBalance).Take(5).ToList();

        var activity = sales.Select(s => new BusinessActivityDto("Sale", s.Id, s.Customer?.Name ?? "Customer", s.SaleNumber, s.TotalAmount, s.SoldAt))
            .Concat(sales.SelectMany(s => s.Payments.Where(p => !p.IsReversed).Select(p => new BusinessActivityDto("Customer payment", p.Id, s.Customer?.Name ?? "Customer", s.SaleNumber, p.Amount, p.PaidAt))))
            .Concat(purchases.Select(p => new BusinessActivityDto("Purchase", p.Id, p.Supplier?.Name ?? "Supplier", p.PurchaseNumber, p.TotalAmount, p.PurchasedAt)))
            .Concat(purchases.SelectMany(p => p.Payments.Where(x => !x.IsReversed).Select(x => new BusinessActivityDto("Supplier payment", x.Id, p.Supplier?.Name ?? "Supplier", p.PurchaseNumber, x.Amount, x.PaidAt))))
            .Concat(expenses.Select(e => new BusinessActivityDto("Expense", e.Id, e.Category, e.Description ?? "Expense", e.Amount, e.ExpenseDate)))
            .OrderByDescending(a => a.OccurredAt).Take(10).ToList();

        var todaySalesAmount = Money(sales.Where(s => s.SoldAt >= todayStart && s.SoldAt < todayEnd).Sum(s => s.TotalAmount));
        var todayPaymentsAmount = Money(sales.SelectMany(s => s.Payments).Where(p => !p.IsReversed && p.PaidAt >= todayStart && p.PaidAt < todayEnd).Sum(p => p.Amount));
        var todayPurchasesAmount = Money(purchases.Where(p => p.PurchasedAt >= todayStart && p.PurchasedAt < todayEnd).Sum(p => p.TotalAmount));
        var todaySupplierPaymentsAmount = Money(purchases.SelectMany(p => p.Payments).Where(p => !p.IsReversed && p.PaidAt >= todayStart && p.PaidAt < todayEnd).Sum(p => p.Amount));
        var todayExpensesAmount = Money(expenses.Where(e => e.ExpenseDate >= todayStart && e.ExpenseDate < todayEnd).Sum(e => e.Amount));

        var periodSalesList = sales.Where(s => s.SoldAt >= periodStart && s.SoldAt < periodEnd).ToList();
        var periodSalesAmount = Money(periodSalesList.Sum(s => s.TotalAmount));
        var periodCogsAmount = Money(periodSalesList.SelectMany(s => s.Items).Where(i => i.UnitCost.HasValue).Sum(i => i.Quantity * i.UnitCost!.Value));
        var periodPaymentsAmount = Money(sales.SelectMany(s => s.Payments).Where(p => !p.IsReversed && p.PaidAt >= periodStart && p.PaidAt < periodEnd).Sum(p => p.Amount));
        var periodPurchasesAmount = Money(purchases.Where(p => p.PurchasedAt >= periodStart && p.PurchasedAt < periodEnd).Sum(p => p.TotalAmount));
        var periodSupplierPaymentsAmount = Money(purchases.SelectMany(p => p.Payments).Where(p => !p.IsReversed && p.PaidAt >= periodStart && p.PaidAt < periodEnd).Sum(p => p.Amount));
        var periodExpensesAmount = Money(expenses.Where(e => e.ExpenseDate >= periodStart && e.ExpenseDate < periodEnd).Sum(e => e.Amount));
        var periodNetProfit = Money(periodSalesAmount - periodCogsAmount - periodExpensesAmount);

        var totalOutstandingCustomers = Money(sales.Sum(s => s.TotalAmount - s.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount)));
        var totalOutstandingSuppliers = Money(purchases.Sum(p => p.TotalAmount - p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)));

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
            periodNetProfit
        ));
    }

    private async Task<Purchase?> FindPurchase(Guid tenantId, Guid id, bool noTracking)
    {
        var query = db.Purchases.Where(p => p.TenantId == tenantId && p.Id == id)
            .Include(p => p.Supplier).Include(p => p.Items).Include(p => p.Payments).AsQueryable();
        return await (noTracking ? query.AsNoTracking() : query).FirstOrDefaultAsync();
    }
    private static SupplierDto MapSupplier(Supplier s, string currency) => MapDashboardSupplier(s, s.Purchases.Where(p => p.Status == "Posted").ToList(), currency);
    private static SupplierDto MapDashboardSupplier(Supplier s, List<Purchase> purchases, string currency)
    { var total = Money(purchases.Sum(p => p.TotalAmount)); var paid = Money(purchases.SelectMany(p => p.Payments.Where(p => !p.IsReversed)).Sum(p => p.Amount)); return new(s.Id, s.Name, s.Phone, s.Email, s.Address, s.Notes, s.Status, currency, total, paid, Money(total - paid), purchases.Count, s.CreatedAt, s.PaymentTermsDays); }
    private static BusinessCustomerDto MapDashboardCustomer(Customer c, List<Sale> sales, string currency)
    { var total = Money(sales.Sum(s => s.TotalAmount)); var paid = Money(sales.SelectMany(s => s.Payments.Where(p => !p.IsReversed)).Sum(p => p.Amount)); return new(c.Id, c.Name, c.Phone, c.Email, c.Address, c.Notes, c.Status, currency, total, paid, Money(total - paid), sales.Count, c.CreatedAt); }
    private static PurchaseDto MapPurchase(Purchase p)
    { var paid = Money(p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)); var balance = p.Status == "Voided" ? 0m : Money(p.TotalAmount - paid); return new(p.Id, p.PurchaseNumber, p.SupplierId, p.Supplier?.Name ?? "Supplier", p.Currency, p.TotalAmount, paid, balance, p.Status == "Voided" ? "Voided" : balance == 0 ? "Paid" : paid > 0 ? "Partially paid" : "Unpaid", p.Status, p.Notes, p.PurchasedAt, p.CreatedAt, p.Items.Select(i => new PurchaseItemDto(i.Id, i.ProductId, i.Description, i.Unit, i.Quantity, i.UnitCost, i.LineTotal)).ToList(), p.Payments.OrderByDescending(x => x.PaidAt).Select(x => new PurchasePaymentDto(x.Id, x.PurchaseId, p.PurchaseNumber, x.SupplierId, x.Amount, x.Currency, x.Method, x.Reference, x.Notes, x.PaidAt, x.IsReversed, x.ReversedAt, x.ReversalReason)).ToList(), p.InvoiceImageDataUrl, p.DueDate); }
    private static BusinessExpenseDto MapExpense(BusinessExpense e) => new(e.Id, e.Category, e.Amount, e.Currency, e.Description, e.ExpenseDate, e.CreatedAt, e.ReceiptImageDataUrl);

    public async Task<ApiResult<SupplierAccountPaymentResultDto>> RecordSupplierAccountPaymentAsync(
        Guid tenantId, Guid supplierId, string idempotencyKey, RecordSupplierAccountPaymentRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<SupplierAccountPaymentResultDto>.Fail(keyError);
        if (request.Amount <= 0 || Scale(request.Amount) > 4)
            return ApiResult<SupplierAccountPaymentResultDto>.Fail("Payment amount must be positive with at most four decimal places.");

        var requestHash = Hash(new { supplierId, request.Amount, request.Method, request.Reference, request.Notes, request.PaidAt });
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);

        var prefix = $"{idempotencyKey}:";
        var candidatePayments = await db.PurchasePayments.AsNoTracking()
            .Where(p => p.TenantId == tenantId
                && p.IdempotencyKey != null
                && (p.IdempotencyKey == idempotencyKey || p.IdempotencyKey.StartsWith(prefix)))
            .OrderBy(p => p.IdempotencyKey)
            .ToListAsync();

        var existingPayments = candidatePayments
            .Where(p => IsAccountPaymentAllocationKey(p.IdempotencyKey, idempotencyKey))
            .ToList();

        if (existingPayments.Count > 0)
        {
            if (existingPayments.Any(p => p.SupplierId != supplierId || p.RequestHash != requestHash))
                return ApiResult<SupplierAccountPaymentResultDto>.Fail("This idempotency key was already used for a different payment.");

            var purchaseIds = existingPayments.Select(p => p.PurchaseId).Distinct().ToList();
            var replayPurchases = await db.Purchases.AsNoTracking()
                .Where(p => p.TenantId == tenantId && purchaseIds.Contains(p.Id))
                .Include(p => p.Supplier)
                .Include(p => p.Items)
                .Include(p => p.Payments)
                .OrderBy(p => p.PurchasedAt).ThenBy(p => p.CreatedAt)
                .ToListAsync();

            var allSupplierPurchases = await db.Purchases.AsNoTracking()
                .Where(p => p.TenantId == tenantId && p.SupplierId == supplierId && p.Status == "Posted")
                .Include(p => p.Payments)
                .ToListAsync();

            var totalAllocated = Money(existingPayments.Sum(p => p.Amount));
            var remainingBalance = Money(allSupplierPurchases.Sum(p => p.TotalAmount - p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)));

            if (write != null) await write.CommitAsync();

            return ApiResult<SupplierAccountPaymentResultDto>.Ok(new(
                TotalAmountPaid: Money(request.Amount),
                TotalAllocated: totalAllocated,
                RemainingBalance: remainingBalance,
                AffectedPurchases: replayPurchases.Select(MapPurchase).ToList()
            ));
        }

        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == supplierId && s.Status == "Active");
        if (supplier == null) return ApiResult<SupplierAccountPaymentResultDto>.Fail("Supplier not found.");

        var openPurchases = await db.Purchases
            .Where(p => p.TenantId == tenantId && p.SupplierId == supplierId && p.Status == "Posted")
            .Include(p => p.Supplier)
            .Include(p => p.Items)
            .Include(p => p.Payments)
            .OrderBy(p => p.PurchasedAt)
            .ThenBy(p => p.CreatedAt)
            .ToListAsync();

        var unpaidPurchases = openPurchases.Where(p => Money(p.TotalAmount - p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)) > 0).ToList();
        var totalOutstanding = Money(unpaidPurchases.Sum(p => p.TotalAmount - p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)));
        if (totalOutstanding <= 0)
            return ApiResult<SupplierAccountPaymentResultDto>.Fail("Supplier does not have any outstanding balance.");

        if (request.Amount > totalOutstanding)
            return ApiResult<SupplierAccountPaymentResultDto>.Fail($"Payment amount cannot exceed the total outstanding balance of {totalOutstanding}.");

        var remainingToAllocate = Money(request.Amount);
        var paidAt = Utc(request.PaidAt ?? DateTime.UtcNow);
        var affectedPurchases = new List<PurchaseDto>();
        var paymentIndex = 1;

        foreach (var purchase in unpaidPurchases)
        {
            if (remainingToAllocate <= 0) break;

            var purchasePaid = Money(purchase.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount));
            var purchaseRemaining = Money(purchase.TotalAmount - purchasePaid);
            var paymentPortion = Math.Min(remainingToAllocate, purchaseRemaining);

            var payment = new PurchasePayment
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                PurchaseId = purchase.Id,
                SupplierId = supplier.Id,
                Amount = Money(paymentPortion),
                Currency = purchase.Currency,
                Method = NormalizeMethod(request.Method),
                Reference = Clean(request.Reference) ?? $"Account Payment ({purchase.PurchaseNumber})",
                Notes = Clean(request.Notes),
                IdempotencyKey = $"{idempotencyKey}:{paymentIndex++}",
                RequestHash = requestHash,
                PaidAt = paidAt,
                CreatedAt = DateTime.UtcNow,
                Supplier = supplier,
                Purchase = purchase
            };

            purchase.Payments.Add(payment);
            db.PurchasePayments.Add(payment);
            purchase.UpdatedAt = DateTime.UtcNow;

            remainingToAllocate = Money(remainingToAllocate - paymentPortion);
            affectedPurchases.Add(MapPurchase(purchase));
        }

        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();

        var newTotalOutstanding = Money(totalOutstanding - request.Amount);
        return ApiResult<SupplierAccountPaymentResultDto>.Ok(new(
            TotalAmountPaid: Money(request.Amount),
            TotalAllocated: Money(request.Amount - remainingToAllocate),
            RemainingBalance: newTotalOutstanding,
            AffectedPurchases: affectedPurchases
        ));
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
            .Where(p => p.TenantId == tenantId && p.Status == "Posted")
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
                Balance = Money(s.TotalAmount - s.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount)),
                AgeDays = (now - s.SoldAt).TotalDays
            })
            .Where(x => x.Balance > 0 && x.AgeDays >= 30)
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
            .SumAsync(s => (decimal?)s.TotalAmount) ?? 0m;

        var lastWeekSales = await db.Sales.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted && s.SoldAt >= lastWeekStart && s.SoldAt < lastWeekEnd)
            .SumAsync(s => (decimal?)s.TotalAmount) ?? 0m;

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
            .Where(p => p.TenantId == tenantId && p.Status == "Posted")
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
            return ApiResult<RecurringExpenseTemplateDto>.Fail("Amount must be greater than zero.");
        if (string.IsNullOrWhiteSpace(request.Category))
            return ApiResult<RecurringExpenseTemplateDto>.Fail("Category is required.");

        var validFrequencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "daily", "weekly", "monthly", "quarterly", "yearly" };
        var frequency = request.Frequency.Trim().ToLowerInvariant();
        if (!validFrequencies.Contains(frequency))
            return ApiResult<RecurringExpenseTemplateDto>.Fail("Frequency must be daily, weekly, monthly, quarterly, or yearly.");

        var currency = !string.IsNullOrWhiteSpace(request.Currency) ? request.Currency.Trim().ToUpperInvariant() : await Currency(tenantId);

        var template = new RecurringExpenseTemplate
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Category = request.Category.Trim(),
            Amount = Money(request.Amount),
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
            return ApiResult<RecurringExpenseTemplateDto>.Fail("Recurring expense template not found.");

        if (request.Amount.HasValue)
        {
            if (request.Amount.Value <= 0)
                return ApiResult<RecurringExpenseTemplateDto>.Fail("Amount must be greater than zero.");
            template.Amount = Money(request.Amount.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Category))
            template.Category = request.Category.Trim();

        if (!string.IsNullOrWhiteSpace(request.Frequency))
        {
            var validFrequencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "daily", "weekly", "monthly", "quarterly", "yearly" };
            var freq = request.Frequency.Trim().ToLowerInvariant();
            if (!validFrequencies.Contains(freq))
                return ApiResult<RecurringExpenseTemplateDto>.Fail("Frequency must be daily, weekly, monthly, quarterly, or yearly.");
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
            return ApiResult<bool>.Fail("Recurring expense template not found.");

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
            return ApiResult<ProductSmartDefaultsDto>.Fail("Product not found.");

        decimal? lastCost = null;

        if (supplierId.HasValue)
        {
            var item = await db.PurchaseItems.AsNoTracking()
                .Include(pi => pi.Purchase)
                .Where(pi => pi.TenantId == tenantId && pi.ProductId == productId && pi.Purchase.SupplierId == supplierId.Value && pi.Purchase.Status != "Voided")
                .OrderByDescending(pi => pi.Purchase.PurchasedAt)
                .FirstOrDefaultAsync(ct);

            if (item != null)
                lastCost = item.UnitCost;
        }

        if (!lastCost.HasValue)
        {
            var lastGeneralItem = await db.PurchaseItems.AsNoTracking()
                .Include(pi => pi.Purchase)
                .Where(pi => pi.TenantId == tenantId && pi.ProductId == productId && pi.Purchase.Status != "Voided")
                .OrderByDescending(pi => pi.Purchase.PurchasedAt)
                .FirstOrDefaultAsync(ct);

            if (lastGeneralItem != null)
                lastCost = lastGeneralItem.UnitCost;
            else if (product.CostPrice > 0)
                lastCost = product.CostPrice;
        }

        var usualSupplierGroup = await db.PurchaseItems.AsNoTracking()
            .Include(pi => pi.Purchase)
            .Where(pi => pi.TenantId == tenantId && pi.ProductId == productId && pi.Purchase.Status != "Voided")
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
            return ApiResult<SupplierSmartDefaultsDto>.Fail("Supplier not found.");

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
            var total = Money(sales.Sum(s => s.TotalAmount));
            var paid = Money(sales.SelectMany(s => s.Payments).Where(p => !p.IsReversed).Sum(p => p.Amount));
            var debt = Money(total - paid);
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
