using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;

namespace Tenvora.Api.Services;

internal readonly record struct AccountPaymentInput(
    decimal Amount,
    string? Method,
    string? Reference,
    string? Notes,
    DateTime? PaidAt);

internal sealed class AccountPaymentAdapter<TParty, TDocument, TPayment, TDocumentDto, TResultDto>
{
    public required string PartyLabel { get; init; }
    public required string PartyNotFoundKey { get; init; }
    public required string NoOutstandingBalanceKey { get; init; }
    public required Func<AppDbContext, Guid, string, string, Task<List<TPayment>>> LoadCandidatePaymentsAsync { get; init; }
    public required Func<TPayment, string?> GetPaymentIdempotencyKey { get; init; }
    public required Func<TPayment, Guid> GetPaymentPartyId { get; init; }
    public required Func<TPayment, string?> GetPaymentRequestHash { get; init; }
    public required Func<TPayment, Guid> GetPaymentDocumentId { get; init; }
    public required Func<TPayment, decimal> GetPaymentAmount { get; init; }
    public required Func<TPayment, Guid?> GetPaymentBatchId { get; init; }
    public required Func<AppDbContext, Guid, List<Guid>, Task<List<TDocument>>> LoadReplayDocumentsAsync { get; init; }
    public required Func<AppDbContext, Guid, Guid, Task<List<TDocument>>> LoadAllPostedDocumentsNoTrackingAsync { get; init; }
    public required Func<AppDbContext, Guid, Guid, Task<TParty?>> LoadActivePartyAsync { get; init; }
    public required Func<AppDbContext, Guid, Guid, Task<List<TDocument>>> LoadOpenPostedDocumentsTrackedAsync { get; init; }
    public required Func<TDocument, decimal> GetDocumentOutstanding { get; init; }
    public required Func<AppDbContext, Guid, TParty, TDocument, decimal, AccountPaymentInput, string, string, DateTime, Guid, Task> AttachAllocationPaymentAsync { get; init; }
    public required Func<TDocument, TDocumentDto> MapDocument { get; init; }
    public required Func<decimal, decimal, decimal, List<TDocumentDto>, Guid?, TResultDto> BuildResult { get; init; }
}

internal static class AccountPaymentAllocator
{
    public static Task<ApiResult<CustomerAccountPaymentResultDto>> AllocateCustomerPaymentAsync(
        AppDbContext db,
        Guid tenantId,
        Guid customerId,
        string idempotencyKey,
        string requestHash,
        RecordCustomerAccountPaymentRequest request,
        Func<Sale, SaleSummaryDto> mapSale,
        IAppLocalizer? localizer = null)
    {
        var adapter = new AccountPaymentAdapter<Customer, Sale, Payment, SaleSummaryDto, CustomerAccountPaymentResultDto>
        {
            PartyLabel = "Customer",
            PartyNotFoundKey = "error.customer_not_found",
            NoOutstandingBalanceKey = "error.customer_no_outstanding_balance",
            LoadCandidatePaymentsAsync = (ctx, tid, key, prefix) => ctx.BusinessPayments.AsNoTracking()
                .Where(p => p.TenantId == tid
                    && p.IdempotencyKey != null
                    && (p.IdempotencyKey == key || p.IdempotencyKey.StartsWith(prefix)))
                .OrderBy(p => p.IdempotencyKey)
                .ToListAsync(),
            GetPaymentIdempotencyKey = p => p.IdempotencyKey,
            GetPaymentPartyId = p => p.CustomerId,
            GetPaymentRequestHash = p => p.RequestHash,
            GetPaymentDocumentId = p => p.SaleId,
            GetPaymentAmount = p => p.Amount,
            GetPaymentBatchId = p => p.PaymentBatchId,
            LoadReplayDocumentsAsync = (ctx, tid, ids) => ctx.Sales.AsNoTracking()
                .Where(s => s.TenantId == tid && ids.Contains(s.Id))
                .Include(s => s.Customer)
                .Include(s => s.Items)
                .Include(s => s.Payments)
                .OrderBy(s => s.SoldAt).ThenBy(s => s.CreatedAt)
                .ToListAsync(),
            LoadAllPostedDocumentsNoTrackingAsync = (ctx, tid, pid) => ctx.Sales.AsNoTracking()
                .Where(s => s.TenantId == tid && s.CustomerId == pid && s.Status == SaleStatuses.Posted)
                .Include(s => s.Payments)
                .ToListAsync(),
            LoadActivePartyAsync = (ctx, tid, pid) =>
                ctx.Customers.FirstOrDefaultAsync(c => c.TenantId == tid && c.Id == pid && c.Status == "Active"),
            LoadOpenPostedDocumentsTrackedAsync = (ctx, tid, pid) => ctx.Sales
                .Where(s => s.TenantId == tid && s.CustomerId == pid && s.Status == SaleStatuses.Posted)
                .Include(s => s.Customer)
                .Include(s => s.Items)
                .Include(s => s.Payments)
                .OrderBy(s => s.SoldAt)
                .ThenBy(s => s.CreatedAt)
                .ToListAsync(),
            GetDocumentOutstanding = s => Money(Math.Max(0m, s.TotalAmount - s.ReturnedAmount - s.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount))),
            AttachAllocationPaymentAsync = async (ctx, tid, customer, sale, portion, input, allocationKey, hash, paidAt, batchId) =>
            {
                var payment = new Payment
                {
                    Id = Guid.NewGuid(),
                    TenantId = tid,
                    SaleId = sale.Id,
                    CustomerId = customer.Id,
                    Amount = Money(portion),
                    Currency = sale.Currency,
                    Method = NormalizeMethod(input.Method),
                    Reference = Clean(input.Reference) ?? $"Account Payment ({sale.SaleNumber})",
                    Notes = Clean(input.Notes),
                    IdempotencyKey = allocationKey,
                    RequestHash = hash,
                    PaidAt = paidAt,
                    CreatedAt = DateTime.UtcNow,
                    PaymentBatchId = batchId,
                    Customer = customer,
                    Sale = sale
                };

                sale.Payments.Add(payment);
                ctx.BusinessPayments.Add(payment);
                sale.UpdatedAt = DateTime.UtcNow;

                await WebhookOutboxService.EnqueueAsync(
                    ctx,
                    tid,
                    WebhookEventTypes.PaymentReceived,
                    payment.Id.ToString("N"),
                    new
                    {
                        paymentId = payment.Id,
                        saleId = payment.SaleId,
                        customerId = payment.CustomerId,
                        amount = payment.Amount,
                        currency = payment.Currency,
                        method = payment.Method,
                        paidAt = payment.PaidAt
                    });
            },
            MapDocument = mapSale,
            BuildResult = (paid, allocated, remaining, docs, batchId) => new(
                TotalAmountPaid: paid,
                TotalAllocated: allocated,
                RemainingBalance: remaining,
                AffectedSales: docs,
                PaymentBatchId: batchId)
        };

        return AllocateAsync(
            db,
            tenantId,
            customerId,
            idempotencyKey,
            requestHash,
            new AccountPaymentInput(request.Amount, request.Method, request.Reference, request.Notes, request.PaidAt),
            adapter,
            localizer);
    }

    public static Task<ApiResult<SupplierAccountPaymentResultDto>> AllocateSupplierPaymentAsync(
        AppDbContext db,
        Guid tenantId,
        Guid supplierId,
        string idempotencyKey,
        string requestHash,
        RecordSupplierAccountPaymentRequest request,
        Func<Purchase, PurchaseDto> mapPurchase,
        IAppLocalizer? localizer = null)
    {
        var adapter = new AccountPaymentAdapter<Supplier, Purchase, PurchasePayment, PurchaseDto, SupplierAccountPaymentResultDto>
        {
            PartyLabel = "Supplier",
            PartyNotFoundKey = "error.supplier_not_found",
            NoOutstandingBalanceKey = "error.supplier_no_outstanding_balance",
            LoadCandidatePaymentsAsync = (ctx, tid, key, prefix) => ctx.PurchasePayments.AsNoTracking()
                .Where(p => p.TenantId == tid
                    && p.IdempotencyKey != null
                    && (p.IdempotencyKey == key || p.IdempotencyKey.StartsWith(prefix)))
                .OrderBy(p => p.IdempotencyKey)
                .ToListAsync(),
            GetPaymentIdempotencyKey = p => p.IdempotencyKey,
            GetPaymentPartyId = p => p.SupplierId,
            GetPaymentRequestHash = p => p.RequestHash,
            GetPaymentDocumentId = p => p.PurchaseId,
            GetPaymentAmount = p => p.Amount,
            GetPaymentBatchId = p => p.PaymentBatchId,
            LoadReplayDocumentsAsync = (ctx, tid, ids) => ctx.Purchases.AsNoTracking()
                .Where(p => p.TenantId == tid && ids.Contains(p.Id))
                .Include(p => p.Supplier)
                .Include(p => p.Items)
                .Include(p => p.Payments)
                .OrderBy(p => p.PurchasedAt).ThenBy(p => p.CreatedAt)
                .ToListAsync(),
            LoadAllPostedDocumentsNoTrackingAsync = (ctx, tid, pid) => ctx.Purchases.AsNoTracking()
                .Where(p => p.TenantId == tid && p.SupplierId == pid && p.Status == PurchaseStatuses.Posted)
                .Include(p => p.Payments)
                .ToListAsync(),
            LoadActivePartyAsync = (ctx, tid, pid) =>
                ctx.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tid && s.Id == pid && s.Status == "Active"),
            LoadOpenPostedDocumentsTrackedAsync = (ctx, tid, pid) => ctx.Purchases
                .Where(p => p.TenantId == tid && p.SupplierId == pid && p.Status == PurchaseStatuses.Posted)
                .Include(p => p.Supplier)
                .Include(p => p.Items)
                .Include(p => p.Payments)
                .OrderBy(p => p.PurchasedAt)
                .ThenBy(p => p.CreatedAt)
                .ToListAsync(),
            GetDocumentOutstanding = p => Money(p.TotalAmount - p.Payments.Where(x => !x.IsReversed).Sum(x => x.Amount)),
            AttachAllocationPaymentAsync = (ctx, tid, supplier, purchase, portion, input, allocationKey, hash, paidAt, batchId) =>
            {
                var payment = new PurchasePayment
                {
                    Id = Guid.NewGuid(),
                    TenantId = tid,
                    PurchaseId = purchase.Id,
                    SupplierId = supplier.Id,
                    Amount = Money(portion),
                    Currency = purchase.Currency,
                    Method = NormalizeMethod(input.Method),
                    Reference = Clean(input.Reference) ?? $"Account Payment ({purchase.PurchaseNumber})",
                    Notes = Clean(input.Notes),
                    IdempotencyKey = allocationKey,
                    RequestHash = hash,
                    PaidAt = paidAt,
                    CreatedAt = DateTime.UtcNow,
                    PaymentBatchId = batchId,
                    Supplier = supplier,
                    Purchase = purchase
                };

                purchase.Payments.Add(payment);
                ctx.PurchasePayments.Add(payment);
                purchase.UpdatedAt = DateTime.UtcNow;
                return Task.CompletedTask;
            },
            MapDocument = mapPurchase,
            BuildResult = (paid, allocated, remaining, docs, batchId) => new(
                TotalAmountPaid: paid,
                TotalAllocated: allocated,
                RemainingBalance: remaining,
                AffectedPurchases: docs,
                PaymentBatchId: batchId)
        };

        return AllocateAsync(
            db,
            tenantId,
            supplierId,
            idempotencyKey,
            requestHash,
            new AccountPaymentInput(request.Amount, request.Method, request.Reference, request.Notes, request.PaidAt),
            adapter,
            localizer);
    }

    internal static async Task<ApiResult<TResultDto>> AllocateAsync<TParty, TDocument, TPayment, TDocumentDto, TResultDto>(
        AppDbContext db,
        Guid tenantId,
        Guid partyId,
        string idempotencyKey,
        string requestHash,
        AccountPaymentInput input,
        AccountPaymentAdapter<TParty, TDocument, TPayment, TDocumentDto, TResultDto> adapter,
        IAppLocalizer? localizer = null)
        where TParty : class
    {
        var loc = localizer ?? new AppLocalizer();
        var keyError = ValidateKey(idempotencyKey, loc);
        if (keyError != null) return ApiResult<TResultDto>.Validation(keyError, "idempotency_key_invalid");
        var tenantCurrency = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.BaseCurrency)
            .FirstOrDefaultAsync() ?? "VND";
        if (input.Amount <= 0 || !BusinessService.HasValidMonetaryScale(input.Amount, tenantCurrency))
            return ApiResult<TResultDto>.Validation(
                loc.GetString(BusinessService.IsZeroDecimalCurrency(tenantCurrency)
                    ? "error.payment_amount_vnd_invalid"
                    : "error.payment_amount_invalid"),
                "payment_amount_invalid");

        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);

        var prefix = $"{idempotencyKey}:";
        var candidatePayments = await adapter.LoadCandidatePaymentsAsync(db, tenantId, idempotencyKey, prefix);
        var existingPayments = candidatePayments
            .Where(p => IsAccountPaymentAllocationKey(adapter.GetPaymentIdempotencyKey(p), idempotencyKey))
            .ToList();

        if (existingPayments.Count > 0)
        {
            if (existingPayments.Any(p => adapter.GetPaymentPartyId(p) != partyId || adapter.GetPaymentRequestHash(p) != requestHash))
                return ApiResult<TResultDto>.Conflict(loc.GetString("error.idempotency_conflict_payment"), "idempotency_conflict");

            var docIds = existingPayments.Select(adapter.GetPaymentDocumentId).Distinct().ToList();
            var replayDocs = await adapter.LoadReplayDocumentsAsync(db, tenantId, docIds);
            var allPostedDocs = await adapter.LoadAllPostedDocumentsNoTrackingAsync(db, tenantId, partyId);

            var totalAllocated = Money(existingPayments.Sum(adapter.GetPaymentAmount));
            var remainingBalance = Money(allPostedDocs.Sum(adapter.GetDocumentOutstanding));
            var existingBatchId = existingPayments.Select(adapter.GetPaymentBatchId).FirstOrDefault(id => id.HasValue);

            if (write != null) await write.CommitAsync();

            return ApiResult<TResultDto>.Ok(adapter.BuildResult(
                Money(input.Amount),
                totalAllocated,
                remainingBalance,
                replayDocs.Select(adapter.MapDocument).ToList(),
                existingBatchId));
        }

        var party = await adapter.LoadActivePartyAsync(db, tenantId, partyId);
        if (party == null) return ApiResult<TResultDto>.NotFound(loc.GetString(adapter.PartyNotFoundKey));

        var openDocs = await adapter.LoadOpenPostedDocumentsTrackedAsync(db, tenantId, partyId);
        var unpaidDocs = openDocs.Where(d => adapter.GetDocumentOutstanding(d) > 0).ToList();
        var totalOutstanding = Money(unpaidDocs.Sum(adapter.GetDocumentOutstanding));
        if (totalOutstanding <= 0)
            return ApiResult<TResultDto>.Validation(loc.GetString(adapter.NoOutstandingBalanceKey), "no_outstanding_balance");

        var roundedInputAmount = BusinessService.RoundMoney(input.Amount, tenantCurrency);
        if (roundedInputAmount > totalOutstanding)
            return ApiResult<TResultDto>.Validation(
                loc.GetString("error.payment_exceeds_total_balance", $"{totalOutstanding:0.####}"),
                "payment_exceeds_balance");

        var remainingToAllocate = roundedInputAmount;
        var paidAt = Utc(input.PaidAt ?? DateTime.UtcNow);
        var paymentBatchId = Guid.NewGuid();
        var affectedDocs = new List<TDocumentDto>();
        var paymentIndex = 1;

        foreach (var doc in unpaidDocs)
        {
            if (remainingToAllocate <= 0) break;

            var docRemaining = adapter.GetDocumentOutstanding(doc);
            var paymentPortion = BusinessService.RoundMoney(Math.Min(remainingToAllocate, docRemaining), tenantCurrency);
            var allocationKey = $"{idempotencyKey}:{paymentIndex++}";

            await adapter.AttachAllocationPaymentAsync(
                db,
                tenantId,
                party,
                doc,
                paymentPortion,
                input,
                allocationKey,
                requestHash,
                paidAt,
                paymentBatchId);

            remainingToAllocate = BusinessService.RoundMoney(remainingToAllocate - paymentPortion, tenantCurrency);
            affectedDocs.Add(adapter.MapDocument(doc));
        }

        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();

        var newTotalOutstanding = BusinessService.RoundMoney(totalOutstanding - roundedInputAmount, tenantCurrency);
        return ApiResult<TResultDto>.Ok(adapter.BuildResult(
            roundedInputAmount,
            BusinessService.RoundMoney(roundedInputAmount - remainingToAllocate, tenantCurrency),
            newTotalOutstanding,
            affectedDocs,
            paymentBatchId));
    }

    internal static bool IsAccountPaymentAllocationKey(string? storedKey, string idempotencyKey)
    {
        if (string.IsNullOrEmpty(storedKey)) return false;
        if (string.Equals(storedKey, idempotencyKey, StringComparison.Ordinal)) return true;
        if (storedKey.Length <= idempotencyKey.Length + 1
            || !storedKey.StartsWith(idempotencyKey, StringComparison.Ordinal)
            || storedKey[idempotencyKey.Length] != ':')
        {
            return false;
        }

        var suffix = storedKey.AsSpan(idempotencyKey.Length + 1);
        for (var i = 0; i < suffix.Length; i++)
        {
            if (!char.IsAsciiDigit(suffix[i])) return false;
        }

        return true;
    }

    private static string? ValidateKey(string key, IAppLocalizer localizer) => string.IsNullOrWhiteSpace(key) || key.Trim().Length > 80
        ? localizer.GetString("error.idempotency_key_invalid")
        : null;

    private static string NormalizeMethod(string? method) => string.IsNullOrWhiteSpace(method) ? "Other" : method.Trim();
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static DateTime Utc(DateTime value) => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static decimal Money(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
    private static int Scale(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0x7F;
}
