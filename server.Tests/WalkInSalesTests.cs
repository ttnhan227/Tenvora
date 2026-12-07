using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class WalkInSalesTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(BusinessService Service, Guid TenantId)> SetupAsync(AppDbContext db, string baseCurrency = "VND")
    {
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Hải Sản Cô Ba",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = baseCurrency,
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (new BusinessService(db), tenantId);
    }

    [Fact]
    public async Task WalkInCashSale_AutoProvisionsAndReusesWalkInCustomer_AndBlocksCreditSales()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db, "VND");

        var product = (await service.CreateProductAsync(tenantId, new("Mực ống", null, "kg", 280000m, null, 200000m, 20m, null, true))).Data!;

        // 1. Walk-in cash sale paid in full succeeds and auto-provisions "Khách lẻ"
        var cashSale = await service.CreateSaleAsync(
            tenantId,
            "walkin-cash-1",
            new(null, [new(product.Id, 2m, 270000m)], 540000m, "Cash", null, null, IsWalkIn: true)
        );
        Assert.True(cashSale.Success);
        Assert.Equal("Khách lẻ", cashSale.Data!.CustomerName);
        Assert.Equal(540000m, cashSale.Data.TotalAmount);
        Assert.Equal(0m, cashSale.Data.OutstandingBalance);

        // 2. Second walk-in cash sale reuses the same walk-in customer
        var cashSale2 = await service.CreateSaleAsync(
            tenantId,
            "walkin-cash-2",
            new(null, [new(product.Id, 1m, 280000m)], 280000m, "Cash", null, null, IsWalkIn: true)
        );
        Assert.True(cashSale2.Success);
        Assert.Equal(cashSale.Data.CustomerId, cashSale2.Data!.CustomerId);

        // 3. Walk-in unpaid / credit sale via IsWalkIn flag is strictly rejected
        var unpaidWalkIn = await service.CreateSaleAsync(
            tenantId,
            "walkin-unpaid",
            new(null, [new(product.Id, 1m, 280000m)], 0m, "Cash", null, null, IsWalkIn: true)
        );
        Assert.False(unpaidWalkIn.Success);
        Assert.Contains("Walk-in sales must be paid in full", unpaidWalkIn.Message);

        // 4. Walk-in partial-payment sale via direct walk-in CustomerId is also strictly rejected
        var partialWalkIn = await service.CreateSaleAsync(
            tenantId,
            "walkin-partial",
            new(cashSale.Data.CustomerId, [new(product.Id, 1m, 280000m)], 100000m, "Cash", null, null, IsWalkIn: false)
        );
        Assert.False(partialWalkIn.Success);
        Assert.Contains("Walk-in sales must be paid in full", partialWalkIn.Message);

        // 5. Named customer can still purchase on credit cleanly
        var namedCustomer = (await service.CreateCustomerAsync(tenantId, new("Chị Lan", "0912345678", null, null, null))).Data!;
        var creditSale = await service.CreateSaleAsync(
            tenantId,
            "named-credit",
            new(namedCustomer.Id, [new(product.Id, 1m, 280000m)], 100000m, "Bank transfer", null, null)
        );
        Assert.True(creditSale.Success);
        Assert.Equal(180000m, creditSale.Data!.OutstandingBalance);
    }
}
