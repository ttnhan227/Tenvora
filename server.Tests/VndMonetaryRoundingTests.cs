using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class VndMonetaryRoundingTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(BusinessService Service, Guid TenantId)> SetupAsync(AppDbContext db, string baseCurrency)
    {
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = $"Rounding Test ({baseCurrency})",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = baseCurrency,
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (new BusinessService(db), tenantId);
    }

    [Fact]
    public async Task VndTenant_RejectsFractionalMonetaryInputs_AndRoundsWeightedSaleLineToWholeVnd()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db, "VND");

        var badProduct = await service.CreateProductAsync(tenantId, new("Shrimp", null, "kg", 150000.5m, null));
        Assert.False(badProduct.Success);

        var product = (await service.CreateProductAsync(tenantId, new("Shrimp", null, "kg", 270001.00m, null, 200000m, 10m, null, true))).Data!;
        Assert.Equal(270001m, product.DefaultPrice);

        var customer = (await service.CreateCustomerAsync(tenantId, new("Ms Lan", "0900000009", null, null, null))).Data!;

        var badSalePrice = await service.CreateSaleAsync(tenantId, "vnd-bad-price", new(customer.Id, [new(product.Id, 1m, 150000.25m)], 0m, "Cash", null, null));
        Assert.False(badSalePrice.Success);

        // Weighted quantity (2.5 kg * 270,001 VND = 675,002.5 -> rounds AwayFromZero to 675,003 VND)
        var weightedSale = await service.CreateSaleAsync(tenantId, "vnd-weighted", new(customer.Id, [new(product.Id, 2.5m, 270001m)], 0m, "Cash", null, null));
        Assert.True(weightedSale.Success);
        Assert.Equal(675003m, weightedSale.Data!.TotalAmount);

        var badPayment = await service.RecordPaymentAsync(tenantId, weightedSale.Data.Id, "vnd-bad-pay", new(100000.5m, "Cash", null, null, null));
        Assert.False(badPayment.Success);

        var badAccountPay = await service.RecordCustomerAccountPaymentAsync(tenantId, customer.Id, "vnd-bad-acct", new(100000.5m, "Cash", null, null, null));
        Assert.False(badAccountPay.Success);

        var goodAccountPay = await service.RecordCustomerAccountPaymentAsync(tenantId, customer.Id, "vnd-good-acct", new(100000m, "Cash", null, null, null));
        Assert.True(goodAccountPay.Success);
        Assert.Equal(575003m, goodAccountPay.Data!.RemainingBalance);

        var badExpense = await service.CreateBusinessExpenseAsync(tenantId, "vnd-bad-exp", new("Transport", 50000.75m, null, "Ice delivery", null));
        Assert.False(badExpense.Success);

        var supplier = (await service.CreateSupplierAsync(tenantId, new("Dock Co", null, null, null, null))).Data!;
        var badPurchase = await service.CreatePurchaseAsync(tenantId, "vnd-bad-pur", new(supplier.Id, [new("Shrimp", "kg", 2m, 190000.5m, product.Id)], 0m, "Cash", null, null, null));
        Assert.False(badPurchase.Success);
    }

    [Fact]
    public async Task UsdTenant_PreservesUpToFourDecimalMonetaryPrecision()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db, "USD");

        var product = (await service.CreateProductAsync(tenantId, new("Coffee Beans", null, "kg", 12.50m, null, 8.25m, 10m, null, true))).Data!;
        Assert.Equal(12.50m, product.DefaultPrice);

        var customer = (await service.CreateCustomerAsync(tenantId, new("Cafe A", null, null, null, null))).Data!;
        var sale = await service.CreateSaleAsync(tenantId, "usd-sale-1", new(customer.Id, [new(product.Id, 2.5m, 12.345m)], 10.25m, "Card", null, null));
        Assert.True(sale.Success);
        Assert.Equal(30.8625m, sale.Data!.TotalAmount);
        Assert.Equal(10.25m, sale.Data.PaidAmount);

        var pay = await service.RecordCustomerAccountPaymentAsync(tenantId, customer.Id, "usd-pay-1", new(20.6125m, "Card", null, null, null));
        Assert.True(pay.Success);
        Assert.Equal(0m, pay.Data!.RemainingBalance);

        var expense = await service.CreateBusinessExpenseAsync(tenantId, "usd-exp-1", new("Supplies", 14.99m, null, "Filters", null));
        Assert.True(expense.Success);
        Assert.Equal(14.99m, expense.Data!.Amount);
    }
}
