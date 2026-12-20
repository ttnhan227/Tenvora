using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Common;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;

namespace Tenvora.Api.Services;

public sealed partial class BusinessService
{
    public async Task<ApiResult<SaleReturnDto>> CreateSaleReturnAsync(
        Guid tenantId,
        Guid saleId,
        Guid? userId,
        string idempotencyKey,
        CreateSaleReturnRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<SaleReturnDto>.Validation(keyError, "idempotency_key_invalid");

        if (request.Items == null || request.Items.Count == 0)
            return ApiResult<SaleReturnDto>.Validation(L("error.sale_return_items_required"), "sale_return_items_required");

        if (request.Items.Select(i => i.SaleItemId).Distinct().Count() != request.Items.Count)
            return ApiResult<SaleReturnDto>.Validation(L("error.sale_return_duplicate_item"), "sale_return_duplicate_item");

        var requestHash = Hash(new
        {
            saleId,
            request.RestockInventory,
            request.Reason,
            Items = request.Items.OrderBy(i => i.SaleItemId).ToList()
        });

        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);

        var existing = await db.SaleReturns.AsNoTracking()
            .Include(r => r.Items)
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash)
                return ApiResult<SaleReturnDto>.Conflict(L("error.idempotency_conflict_sale_return"), "idempotency_conflict");
            if (write != null) await write.CommitAsync();
            return ApiResult<SaleReturnDto>.Ok(MapSaleReturn(existing));
        }

        var sale = await db.Sales
            .Include(s => s.Items)
            .Include(s => s.Payments)
            .Include(s => s.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == saleId);
        if (sale == null)
            return ApiResult<SaleReturnDto>.NotFound(L("error.sale_not_found"));

        if (sale.Status != SaleStatuses.Posted || sale.ReplacedBySaleId.HasValue)
            return ApiResult<SaleReturnDto>.Validation(L("error.sale_return_not_posted"), "sale_return_not_posted");

        var returnedByLine = sale.Returns
            .SelectMany(r => r.Items)
            .GroupBy(i => i.SaleItemId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

        var saleItemsById = sale.Items.ToDictionary(i => i.Id);
        var rawReturnLines = new List<(SaleItem Line, decimal Qty, decimal RawLineTotal)>();
        var requestedQtyByLine = new Dictionary<Guid, decimal>();

        foreach (var reqItem in request.Items)
        {
            if (reqItem.Quantity <= 0 || Scale(reqItem.Quantity) > 4)
                return ApiResult<SaleReturnDto>.Validation(L("error.quantity_scale_invalid"), "quantity_invalid");

            if (!saleItemsById.TryGetValue(reqItem.SaleItemId, out var saleItem))
                return ApiResult<SaleReturnDto>.Validation(L("error.sale_return_item_not_found"), "sale_return_item_not_found");

            var alreadyReturned = returnedByLine.GetValueOrDefault(saleItem.Id, 0m);
            var remainingReturnable = Money(saleItem.Quantity - alreadyReturned);
            if (reqItem.Quantity > remainingReturnable)
            {
                return ApiResult<SaleReturnDto>.Validation(
                    L("error.sale_return_qty_exceeds_returnable", saleItem.ProductName, $"{remainingReturnable:0.####}"),
                    "sale_return_qty_exceeds_returnable");
            }

            var rawLineTotal = RoundMoney(reqItem.Quantity * saleItem.UnitPrice, sale.Currency);
            rawReturnLines.Add((saleItem, reqItem.Quantity, rawLineTotal));
            requestedQtyByLine[saleItem.Id] = reqItem.Quantity;
        }

        var subtotal = RoundMoney(sale.Items.Sum(i => i.LineTotal), sale.Currency);
        var remainingReturnableAmount = RoundMoney(Math.Max(0m, sale.TotalAmount - sale.ReturnedAmount), sale.Currency);
        var isFullRemainingReturn = sale.Items.All(si =>
            Money(returnedByLine.GetValueOrDefault(si.Id, 0m) + requestedQtyByLine.GetValueOrDefault(si.Id, 0m)) >= si.Quantity);

        var returnItems = new List<(SaleItem Line, decimal Qty, decimal LineTotal, decimal EffectiveUnitPrice)>();
        decimal totalReturnAmount;

        if (sale.DiscountAmount > 0m && subtotal > 0m)
        {
            var proratedFactor = sale.TotalAmount / subtotal;
            var rawTotal = rawReturnLines.Sum(x => x.RawLineTotal);
            totalReturnAmount = isFullRemainingReturn
                ? remainingReturnableAmount
                : RoundMoney(rawTotal * proratedFactor, sale.Currency);

            if (totalReturnAmount > remainingReturnableAmount)
            {
                return ApiResult<SaleReturnDto>.Validation(
                    L("error.sale_return_total_exceeds_balance", $"{remainingReturnableAmount:0.####}"),
                    "sale_return_total_exceeds_balance");
            }

            if (totalReturnAmount <= 0)
                return ApiResult<SaleReturnDto>.Validation(L("error.sale_return_total_positive"), "sale_return_total_positive");

            var runningSum = 0m;
            for (var idx = 0; idx < rawReturnLines.Count; idx++)
            {
                var (line, qty, rawLineTotal) = rawReturnLines[idx];
                var lineTotal = idx == rawReturnLines.Count - 1
                    ? RoundMoney(Math.Max(0m, totalReturnAmount - runningSum), sale.Currency)
                    : RoundMoney(rawLineTotal * proratedFactor, sale.Currency);
                runningSum += lineTotal;
                var effectiveUnitPrice = qty > 0m ? RoundMoney(lineTotal / qty, sale.Currency) : line.UnitPrice;
                returnItems.Add((line, qty, lineTotal, effectiveUnitPrice));
            }
        }
        else
        {
            totalReturnAmount = RoundMoney(rawReturnLines.Sum(x => x.RawLineTotal), sale.Currency);
            if (totalReturnAmount > remainingReturnableAmount)
            {
                return ApiResult<SaleReturnDto>.Validation(
                    L("error.sale_return_total_exceeds_balance", $"{remainingReturnableAmount:0.####}"),
                    "sale_return_total_exceeds_balance");
            }

            if (totalReturnAmount <= 0)
                return ApiResult<SaleReturnDto>.Validation(L("error.sale_return_total_positive"), "sale_return_total_positive");

            foreach (var (line, qty, rawLineTotal) in rawReturnLines)
            {
                returnItems.Add((line, qty, rawLineTotal, line.UnitPrice));
            }
        }

        var returnDate = Utc(request.ReturnDate ?? DateTime.UtcNow);
        var dayStart = returnDate.Date;
        var next = await db.SaleReturns.CountAsync(r => r.TenantId == tenantId && r.ReturnDate >= dayStart && r.ReturnDate < dayStart.AddDays(1)) + 1;
        var returnNumber = $"RET-{returnDate:yyyyMMdd}-{next:D4}";

        var saleReturn = new SaleReturn
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            SaleId = sale.Id,
            CustomerId = sale.CustomerId,
            ReturnNumber = returnNumber,
            ReturnDate = returnDate,
            TotalReturnAmount = totalReturnAmount,
            RestockInventory = request.RestockInventory,
            Reason = Clean(request.Reason),
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            CreatedAtUtc = DateTime.UtcNow
        };

        var productIds = returnItems.Select(x => x.Line.ProductId).Distinct().ToList();
        var products = await db.Products
            .Where(p => p.TenantId == tenantId && productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        foreach (var (line, qty, lineTotal, effectiveUnitPrice) in returnItems)
        {
            saleReturn.Items.Add(new SaleReturnItem
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                SaleReturnId = saleReturn.Id,
                SaleItemId = line.Id,
                ProductId = line.ProductId,
                ProductName = line.ProductName,
                Unit = line.Unit,
                Quantity = qty,
                UnitPrice = effectiveUnitPrice,
                LineTotal = lineTotal
            });

            if (request.RestockInventory && products.TryGetValue(line.ProductId, out var product) && product.TrackInventory)
            {
                var beforeQty = product.StockQuantity;
                product.StockQuantity = Money(product.StockQuantity + qty);
                product.UpdatedAt = DateTime.UtcNow;

                db.StockAdjustments.Add(new StockAdjustment
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    ProductId = product.Id,
                    QuantityBefore = beforeQty,
                    AdjustmentQuantity = qty,
                    QuantityAfter = product.StockQuantity,
                    Reason = $"Sale return {returnNumber}",
                    Notes = Clean(request.Reason) ?? sale.SaleNumber,
                    UserId = userId,
                    AdjustedAt = returnDate,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        sale.ReturnedAmount = RoundMoney(sale.ReturnedAmount + totalReturnAmount, sale.Currency);
        sale.UpdatedAt = DateTime.UtcNow;

        db.SaleReturns.Add(saleReturn);
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();

        return ApiResult<SaleReturnDto>.Ok(MapSaleReturn(saleReturn));
    }

    public async Task<ApiResult<DebtAgingReportDto>> GetDebtAgingReportAsync(Guid tenantId)
    {
        var now = DateTime.UtcNow;
        var (currency, tz) = await TenantContextAsync(tenantId);
        var localToday = TimeZoneInfo.ConvertTimeFromUtc(now, tz).Date;

        var postedSales = await db.Sales.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted)
            .Include(s => s.Customer)
            .Include(s => s.Payments)
            .ToListAsync();

        decimal currentAmt = 0m, d1To30Amt = 0m, d31To60Amt = 0m, d61To90Amt = 0m, over90Amt = 0m;
        int currentCnt = 0, d1To30Cnt = 0, d31To60Cnt = 0, d61To90Cnt = 0, over90Cnt = 0;

        var openRows = new List<(Sale Sale, decimal Balance, int DaysOverdue)>();

        foreach (var sale in postedSales)
        {
            var paid = Money(sale.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount));
            var balance = Money(Math.Max(0m, sale.TotalAmount - sale.ReturnedAmount - paid));
            if (balance <= 0m) continue;

            var referenceDate = sale.DueDate ?? sale.SoldAt;
            var localRefDate = TimeZoneInfo.ConvertTimeFromUtc(Utc(referenceDate), tz).Date;
            var daysOverdue = (int)Math.Floor((localToday - localRefDate).TotalDays);

            if (daysOverdue <= 0)
            {
                currentAmt = Money(currentAmt + balance);
                currentCnt++;
            }
            else if (daysOverdue <= 30)
            {
                d1To30Amt = Money(d1To30Amt + balance);
                d1To30Cnt++;
            }
            else if (daysOverdue <= 60)
            {
                d31To60Amt = Money(d31To60Amt + balance);
                d31To60Cnt++;
            }
            else if (daysOverdue <= 90)
            {
                d61To90Amt = Money(d61To90Amt + balance);
                d61To90Cnt++;
            }
            else
            {
                over90Amt = Money(over90Amt + balance);
                over90Cnt++;
            }

            openRows.Add((sale, balance, Math.Max(0, daysOverdue)));
        }

        var totalReceivables = Money(currentAmt + d1To30Amt + d31To60Amt + d61To90Amt + over90Amt);
        var totalOverdue = Money(d1To30Amt + d31To60Amt + d61To90Amt + over90Amt);

        var buckets = new List<DebtAgingBucketDto>
        {
            new("current", "Current", currentAmt, currentCnt),
            new("days_1_30", "1–30 days", d1To30Amt, d1To30Cnt),
            new("days_31_60", "31–60 days", d31To60Amt, d31To60Cnt),
            new("days_61_90", "61–90 days", d61To90Amt, d61To90Cnt),
            new("over_90", ">90 days", over90Amt, over90Cnt)
        };

        var topOverdueCustomers = openRows
            .GroupBy(r => r.Sale.CustomerId)
            .Select(g =>
            {
                var customer = g.First().Sale.Customer;
                var totalBal = Money(g.Sum(x => x.Balance));
                var overdueAmt = Money(g.Where(x => x.DaysOverdue > 0).Sum(x => x.Balance));
                var maxDays = g.Max(x => x.DaysOverdue);
                return new DebtAgingCustomerDto(
                    g.Key,
                    customer?.Name ?? "Customer",
                    customer?.Phone,
                    totalBal,
                    overdueAmt,
                    maxDays,
                    g.Count());
            })
            .Where(c => c.OverdueAmount > 0)
            .OrderByDescending(c => c.OverdueAmount)
            .ThenByDescending(c => c.MaxDaysOverdue)
            .Take(10)
            .ToList();

        return ApiResult<DebtAgingReportDto>.Ok(new DebtAgingReportDto(
            currency,
            now,
            totalReceivables,
            totalOverdue,
            buckets,
            topOverdueCustomers));
    }
}
