using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class TransactionCorrectionAndBatchReversalTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(BusinessService Service, Guid TenantId)> SetupAsync(AppDbContext db, string baseCurrency = "VND")
    {
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Vựa Hải Sản Cô Ba",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = baseCurrency,
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (new BusinessService(db), tenantId);
    }

    [Fact]
    public async Task CorrectSale_AtomicallyVoidsOriginalLinksReplacement_AndReplaysIdempotently()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        var shrimp = (await service.CreateProductAsync(tenantId, new("Tôm sú", "TOM-01", "kg", 300_000m, null, 200_000m, 10m, 2m, true))).Data!;
        var customer = (await service.CreateCustomerAsync(tenantId, new("Chị Lan", "0901234567", null, null, null))).Data!;

        // Original sale: 4 kg @ 300k = 1.2M, paid 500k (stock 10 -> 6, debt 700k)
        var original = (await service.CreateSaleAsync(
            tenantId, "sale-orig-1",
            new(customer.Id, [new(shrimp.Id, 4m, 300_000m)], 500_000m, "Cash", "Ghi nhầm 4kg"))).Data!;
        Assert.Equal(6m, (await service.GetProductAsync(tenantId, shrimp.Id)).Data!.StockQuantity);

        // Correct to 3 kg @ 300k = 900k, paid 500k (stock 6 + 4 - 3 = 7, debt 400k)
        var req = new CorrectSaleRequest(customer.Id, [new(shrimp.Id, 3m, 300_000m)], 500_000m, "Cash", "Sửa thành 3kg", Reason: "Nhập nhầm số lượng");
        var corrected = await service.CorrectSaleAsync(tenantId, original.Id, null, "corr-sale-1", req);
        Assert.True(corrected.Success);
        Assert.Equal(original.Id, corrected.Data!.ReplacesSaleId);
        Assert.Equal(900_000m, corrected.Data.TotalAmount);
        Assert.Equal(500_000m, corrected.Data.PaidAmount);
        Assert.Equal(400_000m, corrected.Data.OutstandingBalance);

        // Original is voided, linked via ReplacedBySaleId, and its payment reversed
        var reloadedOrig = (await service.GetSaleAsync(tenantId, original.Id)).Data!;
        Assert.Equal(SaleStatuses.Voided, reloadedOrig.Status);
        Assert.Equal(corrected.Data.Id, reloadedOrig.ReplacedBySaleId);
        Assert.All(reloadedOrig.Payments, p => Assert.True(p.IsReversed));

        // Stock and customer debt reflect only the replacement sale
        Assert.Equal(7m, (await service.GetProductAsync(tenantId, shrimp.Id)).Data!.StockQuantity);
        var cust = (await service.GetCustomerAsync(tenantId, customer.Id)).Data!;
        Assert.Equal(400_000m, cust.Customer.OutstandingBalance);

        // Idempotent replay returns exact replacement without double-applying
        var replay = await service.CorrectSaleAsync(tenantId, original.Id, null, "corr-sale-1", req);
        Assert.True(replay.Success);
        Assert.Equal(corrected.Data.Id, replay.Data!.Id);
        Assert.Equal(7m, (await service.GetProductAsync(tenantId, shrimp.Id)).Data!.StockQuantity);

        // Conflicting idempotency key fails
        var conflict = await service.CorrectSaleAsync(
            tenantId, original.Id, null, "corr-sale-1",
            req with { Notes = "Different payload" });
        Assert.False(conflict.Success);

        // Double-correction on already-replaced sale fails
        var doubleCorrect = await service.CorrectSaleAsync(tenantId, original.Id, null, "corr-sale-2", req);
        Assert.False(doubleCorrect.Success);
    }

    [Fact]
    public async Task CorrectSale_InsufficientStock_LeavesOriginalPostedAndStockUntouched()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        var crab = (await service.CreateProductAsync(tenantId, new("Cua biển", "CUA-01", "kg", 400_000m, null, 250_000m, 5m, 1m, true))).Data!;
        var customer = (await service.CreateCustomerAsync(tenantId, new("Anh Hùng", null, null, null, null))).Data!;

        var original = (await service.CreateSaleAsync(
            tenantId, "sale-orig-2",
            new(customer.Id, [new(crab.Id, 2m, 400_000m)], 800_000m, "Cash"))).Data!;

        // Available after voiding original is 3 + 2 = 5; requesting 8 must fail cleanly
        var fail = await service.CorrectSaleAsync(
            tenantId, original.Id, null, "corr-fail-1",
            new(customer.Id, [new(crab.Id, 8m, 400_000m)], 800_000m, "Cash"));
        Assert.False(fail.Success);

        var reloadedOrig = (await service.GetSaleAsync(tenantId, original.Id)).Data!;
        Assert.Equal(SaleStatuses.Posted, reloadedOrig.Status);
        Assert.Null(reloadedOrig.ReplacedBySaleId);
        Assert.Equal(3m, (await service.GetProductAsync(tenantId, crab.Id)).Data!.StockQuantity);
    }

    [Fact]
    public async Task CorrectPurchase_GuardsSoldStock_AndAtomicallyReplacesWhenSafe()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        var squid = (await service.CreateProductAsync(tenantId, new("Mực ống", "MUC-01", "kg", 250_000m, null, 180_000m, 0m, 2m, true))).Data!;
        var supplier = (await service.CreateSupplierAsync(tenantId, new("Vựa Biển Đông", null, null, null, null))).Data!;
        var customer = (await service.CreateCustomerAsync(tenantId, new("Chị Mai", null, null, null, null))).Data!;

        // Purchase 10 kg (stock 0 -> 10)
        var purchase = (await service.CreatePurchaseAsync(
            tenantId, "pur-orig-1",
            new(supplier.Id, [new("Mực ống", "kg", 10m, 180_000m, squid.Id)], 1_000_000m, "Cash"))).Data!;

        // Sell 4 kg (stock 10 -> 6); now cannot reverse 10 kg!
        var sale = (await service.CreateSaleAsync(
            tenantId, "sale-after-pur",
            new(customer.Id, [new(squid.Id, 4m, 250_000m)], 1_000_000m, "Cash"))).Data!;
        Assert.Equal(6m, (await service.GetProductAsync(tenantId, squid.Id)).Data!.StockQuantity);

        var blocked = await service.CorrectPurchaseAsync(
            tenantId, purchase.Id, null, "corr-pur-blocked",
            new(supplier.Id, [new("Mực ống", "kg", 8m, 180_000m, squid.Id)], 1_000_000m, "Cash"));
        Assert.False(blocked.Success);
        Assert.Equal(PurchaseStatuses.Posted, (await service.GetPurchaseAsync(tenantId, purchase.Id)).Data!.Status);
        Assert.Equal(6m, (await service.GetProductAsync(tenantId, squid.Id)).Data!.StockQuantity);

        // Void the sale so all 10 kg are back in stock, then correct purchase 10 -> 12 kg
        await service.VoidSaleAsync(tenantId, sale.Id, null, new VoidSaleRequest(true, "Hoàn tác"));
        var ok = await service.CorrectPurchaseAsync(
            tenantId, purchase.Id, null, "corr-pur-ok",
            new(supplier.Id, [new("Mực ống", "kg", 12m, 185_000m, squid.Id)], 1_200_000m, "Cash", "Sửa từ 10kg lên 12kg"));
        Assert.True(ok.Success);
        Assert.Equal(purchase.Id, ok.Data!.ReplacesPurchaseId);
        Assert.Equal(12m, (await service.GetProductAsync(tenantId, squid.Id)).Data!.StockQuantity);

        var origReloaded = (await service.GetPurchaseAsync(tenantId, purchase.Id)).Data!;
        Assert.Equal(PurchaseStatuses.Voided, origReloaded.Status);
        Assert.Equal(ok.Data.Id, origReloaded.ReplacedByPurchaseId);
        Assert.All(origReloaded.Payments, p => Assert.True(p.IsReversed));
    }

    [Fact]
    public async Task CustomerAccountPayment_StampsPaymentBatchId_AndReversesBatchInOneCall()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        var fish = (await service.CreateProductAsync(tenantId, new("Cá thu", "CA-01", "kg", 200_000m, null, 150_000m, 20m, 2m, true))).Data!;
        var customer = (await service.CreateCustomerAsync(tenantId, new("Anh Tuấn", null, null, null, null))).Data!;

        // Two unpaid sales: 400k + 600k = 1,000,000 VND
        await service.CreateSaleAsync(tenantId, "batch-s1", new(customer.Id, [new(fish.Id, 2m, 200_000m)], 0m, "Cash"));
        await service.CreateSaleAsync(tenantId, "batch-s2", new(customer.Id, [new(fish.Id, 3m, 200_000m)], 0m, "Cash"));

        // Lump-sum payment of 700k spans both sales (400k on s1, 300k on s2)
        var alloc = await service.RecordCustomerAccountPaymentAsync(
            tenantId, customer.Id, "batch-pay-1",
            new(700_000m, "Bank Transfer", "CK-01", "Thu gộp"));
        Assert.True(alloc.Success);
        Assert.NotNull(alloc.Data!.PaymentBatchId);
        Assert.Equal(300_000m, alloc.Data.RemainingBalance);
        Assert.Equal(2, alloc.Data.AffectedSales.Count);

        var batchId = alloc.Data.PaymentBatchId!.Value;
        Assert.All(alloc.Data.AffectedSales.SelectMany(s => s.Payments), p => Assert.Equal(batchId, p.PaymentBatchId));

        // 1-click reverse entire batch
        var reversed = await service.ReverseCustomerPaymentBatchAsync(
            tenantId, customer.Id, batchId, null, new ReversePaymentRequest("Nhập nhầm khách"));
        Assert.True(reversed.Success);
        Assert.Equal(2, reversed.Data!.ReversedCount);
        Assert.Equal(700_000m, reversed.Data.TotalReversedAmount);

        // Customer debt is restored to full 1,000,000 VND
        var cust = (await service.GetCustomerAsync(tenantId, customer.Id)).Data!;
        Assert.Equal(1_000_000m, cust.Customer.OutstandingBalance);

        // Reversing the same batch again fails cleanly
        var second = await service.ReverseCustomerPaymentBatchAsync(tenantId, customer.Id, batchId, null, null);
        Assert.False(second.Success);
    }
}
