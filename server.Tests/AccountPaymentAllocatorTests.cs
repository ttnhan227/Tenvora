using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class AccountPaymentAllocatorTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(BusinessService Service, Guid TenantId)> SetupAsync(AppDbContext db)
    {
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Allocator Test Co",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = "VND",
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (new BusinessService(db), tenantId);
    }

    [Fact]
    public async Task CustomerAccountPayment_FifoAcrossThreeSales_ExactPayoff_Overpay_Replay_AndConflict()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        var customer = (await service.CreateCustomerAsync(tenantId, new("FIFO Customer", "0900000001", null, null, null))).Data!;
        var product = (await service.CreateProductAsync(tenantId, new("Rice", null, "kg", 100m, null))).Data!;

        var day1 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var sale1 = (await service.CreateSaleAsync(tenantId, "ar-s1", new(customer.Id, [new(product.Id, 1m, 100m)], 0m, "Cash", null, day1))).Data!;
        var sale2 = (await service.CreateSaleAsync(tenantId, "ar-s2", new(customer.Id, [new(product.Id, 2m, 100m)], 0m, "Cash", null, day1.AddDays(1)))).Data!;
        var sale3 = (await service.CreateSaleAsync(tenantId, "ar-s3", new(customer.Id, [new(product.Id, 3m, 100m)], 0m, "Cash", null, day1.AddDays(2)))).Data!;

        db.WebhookEndpoints.Add(new WebhookEndpoint
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Url = "https://hooks.example.com/tenvora",
            SigningSecret = WebhookSignature.GenerateSecret(),
            EventTypes = WebhookEventTypes.PaymentReceived,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        // 1. Over-payment rejected (> 600m)
        var overpay = await service.RecordCustomerAccountPaymentAsync(tenantId, customer.Id, "ar-overpay", new(601m, "Cash"));
        Assert.False(overpay.Success);
        Assert.Equal(0, await db.BusinessPayments.CountAsync(ct));

        // 2. Partial FIFO across 3 sales: 350m pays sale1 (100), sale2 (200), and 50 of sale3
        var partialReq = new RecordCustomerAccountPaymentRequest(350m, "Bank transfer", "REF-1", "Partial FIFO", day1.AddDays(3));
        var partial = await service.RecordCustomerAccountPaymentAsync(tenantId, customer.Id, "ar-pay-1", partialReq);
        Assert.True(partial.Success, partial.Message);
        Assert.Equal(350m, partial.Data!.TotalAllocated);
        Assert.Equal(250m, partial.Data.RemainingBalance);
        Assert.Equal(3, partial.Data.AffectedSales.Count);
        Assert.Equal([sale1.Id, sale2.Id, sale3.Id], partial.Data.AffectedSales.Select(s => s.Id).ToArray());
        Assert.Equal([0m, 0m, 250m], partial.Data.AffectedSales.Select(s => s.OutstandingBalance).ToArray());

        // AR must enqueue one PaymentReceived webhook outbox event per allocated payment
        var paymentOutboxCount = await db.WebhookOutboxEvents
            .CountAsync(e => e.TenantId == tenantId && e.EventType == WebhookEventTypes.PaymentReceived, ct);
        Assert.Equal(3, paymentOutboxCount);

        // 3. Idempotency replay with same key & payload returns same result without extra rows or webhook events
        var replay = await service.RecordCustomerAccountPaymentAsync(tenantId, customer.Id, "ar-pay-1", partialReq);
        Assert.True(replay.Success, replay.Message);
        Assert.Equal(350m, replay.Data!.TotalAllocated);
        Assert.Equal(250m, replay.Data.RemainingBalance);
        Assert.Equal(3, replay.Data.AffectedSales.Count);
        Assert.Equal(3, await db.BusinessPayments.CountAsync(ct));
        Assert.Equal(3, await db.WebhookOutboxEvents
            .CountAsync(e => e.TenantId == tenantId && e.EventType == WebhookEventTypes.PaymentReceived, ct));

        // 4. RequestHash mismatch conflict with reused key
        var conflict = await service.RecordCustomerAccountPaymentAsync(
            tenantId, customer.Id, "ar-pay-1", new(100m, "Cash", "REF-1", "Different amount", day1.AddDays(3)));
        Assert.False(conflict.Success);
        Assert.Contains("already used for a different payment", conflict.Message);

        // 5. Exact remaining balance payoff (250m)
        var exact = await service.RecordCustomerAccountPaymentAsync(tenantId, customer.Id, "ar-pay-2", new(250m, "Cash"));
        Assert.True(exact.Success, exact.Message);
        Assert.Equal(250m, exact.Data!.TotalAllocated);
        Assert.Equal(0m, exact.Data.RemainingBalance);
        Assert.Single(exact.Data.AffectedSales);
        Assert.Equal(sale3.Id, exact.Data.AffectedSales[0].Id);
        Assert.Equal(0m, exact.Data.AffectedSales[0].OutstandingBalance);
    }

    [Fact]
    public async Task SupplierAccountPayment_FifoAcrossThreePurchases_ExactPayoff_Overpay_Replay_AndConflict()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        var supplier = (await service.CreateSupplierAsync(tenantId, new("FIFO Supplier", "0900000002", null, null, null))).Data!;
        var day1 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

        var p1 = (await service.CreatePurchaseAsync(tenantId, "ap-p1", new(supplier.Id, [new("Item 1", "box", 1m, 100m)], 0m, "Cash", null, day1))).Data!;
        var p2 = (await service.CreatePurchaseAsync(tenantId, "ap-p2", new(supplier.Id, [new("Item 2", "box", 2m, 100m)], 0m, "Cash", null, day1.AddDays(1)))).Data!;
        var p3 = (await service.CreatePurchaseAsync(tenantId, "ap-p3", new(supplier.Id, [new("Item 3", "box", 3m, 100m)], 0m, "Cash", null, day1.AddDays(2)))).Data!;

        // 1. Over-payment rejected (> 600m)
        var overpay = await service.RecordSupplierAccountPaymentAsync(tenantId, supplier.Id, "ap-overpay", new(601m, "Cash"));
        Assert.False(overpay.Success);
        Assert.Equal(0, await db.PurchasePayments.CountAsync(ct));

        // 2. Partial FIFO across 3 purchases: 350m pays p1 (100), p2 (200), and 50 of p3
        var partialReq = new RecordSupplierAccountPaymentRequest(350m, "Bank transfer", "SUP-1", "Partial FIFO", day1.AddDays(3));
        var partial = await service.RecordSupplierAccountPaymentAsync(tenantId, supplier.Id, "ap-pay-1", partialReq);
        Assert.True(partial.Success, partial.Message);
        Assert.Equal(350m, partial.Data!.TotalAllocated);
        Assert.Equal(250m, partial.Data.RemainingBalance);
        Assert.Equal(3, partial.Data.AffectedPurchases.Count);
        Assert.Equal([p1.Id, p2.Id, p3.Id], partial.Data.AffectedPurchases.Select(p => p.Id).ToArray());
        Assert.Equal([0m, 0m, 250m], partial.Data.AffectedPurchases.Select(p => p.OutstandingBalance).ToArray());
        Assert.Equal(0, await db.WebhookOutboxEvents.CountAsync(ct));

        // 3. Idempotency replay returns identical totals without duplicating rows
        var replay = await service.RecordSupplierAccountPaymentAsync(tenantId, supplier.Id, "ap-pay-1", partialReq);
        Assert.True(replay.Success, replay.Message);
        Assert.Equal(350m, replay.Data!.TotalAllocated);
        Assert.Equal(250m, replay.Data.RemainingBalance);
        Assert.Equal(3, replay.Data.AffectedPurchases.Count);
        Assert.Equal(3, await db.PurchasePayments.CountAsync(ct));

        // 4. RequestHash mismatch conflict with reused key
        var conflict = await service.RecordSupplierAccountPaymentAsync(
            tenantId, supplier.Id, "ap-pay-1", new(200m, "Cash", "SUP-1", "Different amount", day1.AddDays(3)));
        Assert.False(conflict.Success);
        Assert.Contains("already used for a different payment", conflict.Message);

        // 5. Exact remaining balance payoff (250m)
        var exact = await service.RecordSupplierAccountPaymentAsync(tenantId, supplier.Id, "ap-pay-2", new(250m, "Cash"));
        Assert.True(exact.Success, exact.Message);
        Assert.Equal(250m, exact.Data!.TotalAllocated);
        Assert.Equal(0m, exact.Data.RemainingBalance);
        Assert.Single(exact.Data.AffectedPurchases);
        Assert.Equal(p3.Id, exact.Data.AffectedPurchases[0].Id);
        Assert.Equal(0m, exact.Data.AffectedPurchases[0].OutstandingBalance);
    }

    [Theory]
    [InlineData("pay-1", "pay-1", true)]
    [InlineData("pay-1:1", "pay-1", true)]
    [InlineData("pay-1:12", "pay-1", true)]
    [InlineData("pay-10:1", "pay-1", false)]
    [InlineData("pay-1:abc", "pay-1", false)]
    [InlineData("pay-1:", "pay-1", false)]
    [InlineData(null, "pay-1", false)]
    public void IsAccountPaymentAllocationKey_MatchesExactAndNumericSuffixesOnly(string? storedKey, string key, bool expected)
    {
        Assert.Equal(expected, AccountPaymentAllocator.IsAccountPaymentAllocationKey(storedKey, key));
    }
}
