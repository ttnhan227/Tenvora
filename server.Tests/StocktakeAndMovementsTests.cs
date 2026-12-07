using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class StocktakeAndMovementsTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(BusinessService Service, Guid TenantId)> SetupAsync(AppDbContext db, string baseCurrency = "VND")
    {
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Vựa Hải Sản Minh Tâm",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = baseCurrency,
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (new BusinessService(db), tenantId);
    }

    [Fact]
    public void ProductEntity_TrackInventory_DefaultsToTrue()
    {
        var product = new Product();
        Assert.True(product.TrackInventory);
    }

    [Fact]
    public async Task CreateStockAdjustment_WithTargetQuantity_ComputesDeltaValidatesAndSupportsIdempotency()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        var product = (await service.CreateProductAsync(
            tenantId,
            new("Mực ống", "MUC-01", "kg", 250_000m, null, 180_000m, 20m, 5m, true))).Data!;

        // Negative target rejected
        var neg = await service.CreateStockAdjustmentAsync(
            tenantId, null, new(product.Id, 0m, "physical_count", "Negative test", TargetQuantity: -1m), "tk-neg");
        Assert.False(neg.Success);

        // Zero delta (20 -> 20) rejected
        var zero = await service.CreateStockAdjustmentAsync(
            tenantId, null, new(product.Id, 0m, "physical_count", "No change", TargetQuantity: 20m), "tk-zero");
        Assert.False(zero.Success);

        // Physical count 20 -> 18 computes delta -2
        var first = await service.CreateStockAdjustmentAsync(
            tenantId, null, new(product.Id, 0m, "physical_count", "Kiểm kho cuối ngày", TargetQuantity: 18m), "tk-count-1");
        Assert.True(first.Success);
        Assert.Equal(20m, first.Data!.QuantityBefore);
        Assert.Equal(-2m, first.Data.AdjustmentQuantity);
        Assert.Equal(18m, first.Data.QuantityAfter);

        // Idempotent retry returns the exact same adjustment without double-applying
        var retry = await service.CreateStockAdjustmentAsync(
            tenantId, null, new(product.Id, 0m, "physical_count", "Kiểm kho cuối ngày", TargetQuantity: 18m), "tk-count-1");
        Assert.True(retry.Success);
        Assert.Equal(first.Data.Id, retry.Data!.Id);
        Assert.Equal(18m, retry.Data.QuantityAfter);

        // Conflicting retry with same idempotency key and different target fails
        var conflict = await service.CreateStockAdjustmentAsync(
            tenantId, null, new(product.Id, 0m, "physical_count", "Kiểm kho cuối ngày", TargetQuantity: 15m), "tk-count-1");
        Assert.False(conflict.Success);

        var reloaded = (await service.GetProductAsync(tenantId, product.Id)).Data!;
        Assert.Equal(18m, reloaded.StockQuantity);
    }

    [Fact]
    public async Task GetProducts_FiltersLowStockAndOutOfStock_ExcludingNonTrackedServices()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        await service.CreateProductAsync(tenantId, new("Tôm sú", "TOM-01", "kg", 300_000m, null, 200_000m, 20m, 5m, true));
        await service.CreateProductAsync(tenantId, new("Cua biển", "CUA-01", "kg", 400_000m, null, 300_000m, 3m, 5m, true));
        await service.CreateProductAsync(tenantId, new("Ghẹ xanh", "GHE-01", "kg", 350_000m, null, 250_000m, 0m, 5m, true));
        await service.CreateProductAsync(tenantId, new("Phí giao hàng", "SVC-01", "chuyến", 30_000m, null, 0m, 0m, null, false));

        var lowPaged = await service.GetProductsPagedAsync(tenantId, null, true, 1, 20, stock: "low_stock");
        Assert.True(lowPaged.Success);
        Assert.Single(lowPaged.Data!.Items);
        Assert.Equal("Cua biển", lowPaged.Data.Items[0].Name);

        var outPaged = await service.GetProductsPagedAsync(tenantId, null, true, 1, 20, stock: "out_of_stock");
        Assert.True(outPaged.Success);
        Assert.Single(outPaged.Data!.Items);
        Assert.Equal("Ghẹ xanh", outPaged.Data.Items[0].Name);

        var lowUnpaged = await service.GetProductsAsync(tenantId, null, true, stock: "low_stock");
        Assert.True(lowUnpaged.Success);
        Assert.Single(lowUnpaged.Data!);
        Assert.Equal("Cua biển", lowUnpaged.Data![0].Name);
    }

    [Fact]
    public async Task GetProductMovements_UnifiesPurchasesSalesVoidsAndAdjustments()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db);

        var product = (await service.CreateProductAsync(
            tenantId, new("Cá thu", "CA-01", "kg", 180_000m, null, 120_000m, 10m, 3m, true))).Data!;
        var supplier = (await service.CreateSupplierAsync(tenantId, new("Vựa Biển Đông", null, null, null, null))).Data!;
        var customer = (await service.CreateCustomerAsync(tenantId, new("Chị Hoa", null, null, null, null))).Data!;

        var purchase = await service.CreatePurchaseAsync(
            tenantId,
            "mov-pur-1",
            new(supplier.Id, [new("Cá thu", "kg", 15m, 120_000m, product.Id)], 0m, "Cash", null, DateTime.UtcNow.AddHours(-3), null));
        Assert.True(purchase.Success);

        var sale = await service.CreateSaleAsync(
            tenantId,
            "mov-sale-1",
            new(customer.Id, [new(product.Id, 4m, 180_000m)], 720_000m, "Cash", null, DateTime.UtcNow.AddHours(-2)));
        Assert.True(sale.Success);

        var voided = await service.VoidSaleAsync(tenantId, sale.Data!.Id, null, new VoidSaleRequest(true, "Nhập nhầm"));
        Assert.True(voided.Success);

        var adj = await service.CreateStockAdjustmentAsync(
            tenantId, null, new(product.Id, 0m, "spoilage", "Hao hụt lạnh", TargetQuantity: 23m), "mov-adj-1");
        Assert.True(adj.Success);

        var movements = await service.GetProductMovementsAsync(tenantId, product.Id);
        Assert.True(movements.Success);
        var list = movements.Data!;
        var types = list.Select(m => m.Type).ToList();
        Assert.Contains("purchase", types);
        Assert.Contains("sale", types);
        Assert.Contains("sale_void", types);
        Assert.Contains("adjustment", types);

        var purchaseMove = list.Single(m => m.Type == "purchase");
        Assert.Equal(15m, purchaseMove.QuantityDelta);
        var saleMove = list.Single(m => m.Type == "sale");
        Assert.Equal(-4m, saleMove.QuantityDelta);
        var voidMove = list.Single(m => m.Type == "sale_void");
        Assert.Equal(4m, voidMove.QuantityDelta);
        var adjMove = list.Single(m => m.Type == "adjustment");
        Assert.Equal(-2m, adjMove.QuantityDelta);
        Assert.Equal(25m, adjMove.QuantityBefore);
        Assert.Equal(23m, adjMove.QuantityAfter);
    }
}
