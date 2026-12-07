using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class DebtorFiltersAndTotalsTests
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
    public async Task CustomersPaged_SupportsHasBalanceSortBalanceDesc_AndCrossPageTotalOutstanding()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db, "VND");

        var product = (await service.CreateProductAsync(tenantId, new("Tôm sú", null, "kg", 300000m, null, 200000m, 50m, null, true))).Data!;
        var c1 = (await service.CreateCustomerAsync(tenantId, new("Anh An", "0901111111", null, null, null))).Data!;
        var c2 = (await service.CreateCustomerAsync(tenantId, new("Chị Bình", "0902222222", null, null, null))).Data!;
        var c3 = (await service.CreateCustomerAsync(tenantId, new("Chú Cường", "0903333333", null, null, null))).Data!;
        var cPaid = (await service.CreateCustomerAsync(tenantId, new("Cô Dung", "0904444444", null, null, null))).Data!;

        // Balances: c1 = 300k, c2 = 900k, c3 = 600k, cPaid = 0 -> TotalOutstanding = 1,800,000
        await service.CreateSaleAsync(tenantId, "debt-1", new(c1.Id, [new(product.Id, 1m, 300000m)], 0m, "Cash", null, null));
        await service.CreateSaleAsync(tenantId, "debt-2", new(c2.Id, [new(product.Id, 3m, 300000m)], 0m, "Cash", null, null));
        await service.CreateSaleAsync(tenantId, "debt-3", new(c3.Id, [new(product.Id, 2m, 300000m)], 0m, "Cash", null, null));
        await service.CreateSaleAsync(tenantId, "debt-paid", new(cPaid.Id, [new(product.Id, 1m, 300000m)], 300000m, "Cash", null, null));

        // Page 1 of size 2 with hasBalance=true & sort=balance_desc
        var paged = await service.GetCustomersPagedAsync(tenantId, null, "Active", page: 1, pageSize: 2, hasBalance: true, sort: "balance_desc");
        Assert.True(paged.Success);
        Assert.Equal(3, paged.Data!.TotalCount);
        Assert.Equal(2, paged.Data.TotalPages);
        Assert.Equal(1800000m, paged.Data.TotalOutstanding);
        Assert.Equal(2, paged.Data.Items.Count);
        Assert.Equal("Chị Bình", paged.Data.Items[0].Name);
        Assert.Equal(900000m, paged.Data.Items[0].OutstandingBalance);
        Assert.Equal("Chú Cường", paged.Data.Items[1].Name);
        Assert.Equal(600000m, paged.Data.Items[1].OutstandingBalance);

        // Unpaged list also filters & sorts identically
        var unpaged = await service.GetCustomersAsync(tenantId, null, "Active", hasBalance: true, sort: "balance_desc");
        Assert.True(unpaged.Success);
        Assert.Equal(3, unpaged.Data!.Count);
        Assert.Equal(["Chị Bình", "Chú Cường", "Anh An"], unpaged.Data.Select(c => c.Name).ToArray());
    }

    [Fact]
    public async Task SuppliersPaged_SupportsHasBalanceSortBalanceDesc_AndCrossPageTotalOutstanding()
    {
        await using var db = Db();
        var (service, tenantId) = await SetupAsync(db, "VND");

        var s1 = (await service.CreateSupplierAsync(tenantId, new("Vựa A", null, null, null, null))).Data!;
        var s2 = (await service.CreateSupplierAsync(tenantId, new("Vựa B", null, null, null, null))).Data!;
        var sPaid = (await service.CreateSupplierAsync(tenantId, new("Vựa C", null, null, null, null))).Data!;

        // Payables: s1 = 400k, s2 = 1,200k, sPaid = 0 -> TotalOutstanding = 1,600,000
        await service.CreatePurchaseAsync(tenantId, "sup-1", new(s1.Id, [new("Cá thu", "kg", 2m, 200000m, null)], 0m, "Cash", null, null, null));
        await service.CreatePurchaseAsync(tenantId, "sup-2", new(s2.Id, [new("Mực lá", "kg", 4m, 300000m, null)], 0m, "Cash", null, null, null));
        await service.CreatePurchaseAsync(tenantId, "sup-3", new(sPaid.Id, [new("Đá cây", "cây", 5m, 20000m, null)], 100000m, "Cash", null, null, null));

        var paged = await service.GetSuppliersPagedAsync(tenantId, null, "Active", page: 1, pageSize: 1, hasBalance: true, sort: "balance_desc");
        Assert.True(paged.Success);
        Assert.Equal(2, paged.Data!.TotalCount);
        Assert.Equal(1600000m, paged.Data.TotalOutstanding);
        Assert.Single(paged.Data.Items);
        Assert.Equal("Vựa B", paged.Data.Items[0].Name);
        Assert.Equal(1200000m, paged.Data.Items[0].OutstandingBalance);
    }
}
