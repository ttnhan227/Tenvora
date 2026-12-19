using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class ProductCategoriesAndReportFiltersTests
{
    private static (AppDbContext Db, BusinessService Business, Guid TenantId) Setup(string acceptLanguage = "vi")
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var tenantId = CreateTenant(db, "Tạp Hóa Cô Ba");

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.AcceptLanguage = acceptLanguage;
        var localizer = new AppLocalizer(new HttpContextAccessor { HttpContext = httpContext });
        return (db, new BusinessService(db, localizer), tenantId);
    }

    private static Guid CreateTenant(AppDbContext db, string companyName)
    {
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = companyName,
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = "VND",
            BusinessType = "retail",
            PlanType = "Business",
            Status = "Active"
        });
        db.SaveChanges();
        return tenantId;
    }

    [Fact]
    public async Task ProductCategory_CreateUpdateFilterAndTenantIsolation()
    {
        var (db, business, tenantA) = Setup("vi");
        await using var _ = db;
        var tenantB = CreateTenant(db, "Cửa Hàng Khác");

        var createdA1 = await business.CreateProductAsync(tenantA, new CreateProductRequest(
            "Trà xanh 0 độ", "TX-01", "chai", 10000, null, 7000, 50, 10, true, null, "  Đồ uống  "));
        var createdA2 = await business.CreateProductAsync(tenantA, new CreateProductRequest(
            "Mì gói Hảo Hảo", "MG-01", "gói", 4500, null, 3200, 100, 20, true, null, "Thực phẩm khô"));
        var createdA3 = await business.CreateProductAsync(tenantA, new CreateProductRequest(
            "Nước suối Lavie", "NS-01", "chai", 5000, null, 3000, 0, 10, true, null, "đồ uống"));
        var createdA4 = await business.CreateProductAsync(tenantA, new CreateProductRequest(
            "Bật lửa", "BL-01", "cái", 5000, null, 2500, 30, 5, true, null, "   "));

        // Tenant B product with a distinct category that must never leak to Tenant A
        var createdB = await business.CreateProductAsync(tenantB, new CreateProductRequest(
            "Cà phê hạt", "CF-01", "kg", 220000, null, 150000, 10, 2, true, null, "Đặc sản Tây Nguyên"));

        Assert.True(createdA1.Success);
        Assert.Equal("Đồ uống", createdA1.Data!.Category);
        Assert.Null(createdA4.Data!.Category);
        Assert.True(createdB.Success);

        // Distinct categories for Tenant A: sorted alphabetically, case-insensitively deduplicated, no Tenant B leak
        var catsA = await business.GetDistinctProductCategoriesAsync(tenantA);
        Assert.True(catsA.Success);
        Assert.Equal(2, catsA.Data!.Count);
        Assert.DoesNotContain("Đặc sản Tây Nguyên", catsA.Data);

        var catsB = await business.GetDistinctProductCategoriesAsync(tenantB);
        Assert.True(catsB.Success);
        Assert.Single(catsB.Data!);
        Assert.Equal("Đặc sản Tây Nguyên", catsB.Data![0]);

        // Unpaged & paged category filtering
        var drinks = await business.GetProductsAsync(tenantA, null, true, null, "Đồ uống");
        Assert.True(drinks.Success);
        Assert.Equal(2, drinks.Data!.Count);
        Assert.All(drinks.Data, p => Assert.Equal("đồ uống", p.Category!.ToLowerInvariant()));

        var outOfStockDrinks = await business.GetProductsPagedAsync(tenantA, null, true, 1, 10, "out_of_stock", "Đồ uống");
        Assert.True(outOfStockDrinks.Success);
        Assert.Equal(1, outOfStockDrinks.Data!.TotalCount);
        Assert.Equal("Nước suối Lavie", outOfStockDrinks.Data.Items[0].Name);

        // Update category and clear category
        var updated = await business.UpdateProductAsync(tenantA, createdA2.Data!.Id, new UpdateProductRequest(
            createdA2.Data.Name, createdA2.Data.Sku, createdA2.Data.Unit, createdA2.Data.DefaultPrice,
            true, null, createdA2.Data.CostPrice, null, createdA2.Data.MinStockLevel, true, null, false, "  Đồ ăn nhanh  "));
        Assert.True(updated.Success);
        Assert.Equal("Đồ ăn nhanh", updated.Data!.Category);

        var cleared = await business.UpdateProductAsync(tenantA, createdA2.Data.Id, new UpdateProductRequest(
            createdA2.Data.Name, createdA2.Data.Sku, createdA2.Data.Unit, createdA2.Data.DefaultPrice,
            true, null, createdA2.Data.CostPrice, null, createdA2.Data.MinStockLevel, true, null, false, ""));
        Assert.True(cleared.Success);
        Assert.Null(cleared.Data!.Category);
    }

    [Fact]
    public async Task DashboardCustomDateRange_ComputesInclusiveUtcRangeAndRejectsInvalidRange()
    {
        var (db, business, tenantId) = Setup("vi");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Minh", "0909111222", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Gạo ST25", null, "kg", 30000, null, 20000, 100, 10, true, null, "Lương thực"))).Data!;

        var jan10 = new DateTime(2026, 1, 10, 10, 0, 0, DateTimeKind.Utc);
        var jan20 = new DateTime(2026, 1, 20, 14, 0, 0, DateTimeKind.Utc);
        var feb05 = new DateTime(2026, 2, 5, 9, 0, 0, DateTimeKind.Utc);

        await business.CreateSaleAsync(tenantId, "sale-jan10", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 2, 30000)], PaymentAmount: 60000, PaymentMethod: "Cash", SoldAt: jan10));
        await business.CreateSaleAsync(tenantId, "sale-jan20", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 3, 30000)], PaymentAmount: 90000, PaymentMethod: "Cash", SoldAt: jan20));
        await business.CreateSaleAsync(tenantId, "sale-feb05", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 5, 30000)], PaymentAmount: 150000, PaymentMethod: "Cash", SoldAt: feb05));

        await business.CreateBusinessExpenseAsync(tenantId, "exp-jan15", new CreateBusinessExpenseRequest(
            "Điện nước", 15000, new DateTime(2026, 1, 15, 8, 0, 0, DateTimeKind.Utc), "Tiền điện tháng 1"));
        await business.CreateBusinessExpenseAsync(tenantId, "exp-feb05", new CreateBusinessExpenseRequest(
            "Điện nước", 50000, feb05, "Tiền điện tháng 2"));

        // Custom inclusive UTC range: Jan 10 .. Jan 20 -> 2 sales (150k revenue, 100k COGS, 15k expense -> 35k profit)
        var rangeResult = await business.GetDashboardAsync(
            tenantId,
            "today",
            new DateTime(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 1, 20, 0, 0, 0, DateTimeKind.Utc));

        Assert.True(rangeResult.Success);
        var dto = rangeResult.Data!;
        Assert.Equal("custom", dto.Period);
        Assert.Equal(150000m, dto.PeriodSales);
        Assert.Equal(100000m, dto.PeriodCogs);
        Assert.Equal(15000m, dto.PeriodExpenses);
        Assert.Equal(35000m, dto.PeriodNetProfit);
        Assert.All(dto.RecentActivity, a =>
        {
            Assert.True(a.OccurredAt >= new DateTime(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc));
            Assert.True(a.OccurredAt < new DateTime(2026, 1, 21, 0, 0, 0, DateTimeKind.Utc));
        });

        // Invalid range: from > to -> localized 400
        var invalidResult = await business.GetDashboardAsync(
            tenantId,
            null,
            new DateTime(2026, 2, 10, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.False(invalidResult.Success);
        Assert.Equal(400, invalidResult.StatusCode);
        Assert.Equal("invalid_date_range", invalidResult.ErrorCode);
        Assert.Contains("Ngày bắt đầu", invalidResult.Message);
    }

    [Fact]
    public async Task SalesAndPurchases_FilterByStatusPaymentStatusAndDateRange()
    {
        var (db, business, tenantId) = Setup("en");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Chị Hoa", "0912333444", null, null, null))).Data!;
        var supplier = (await business.CreateSupplierAsync(tenantId, new CreateSupplierRequest("NCC Bình Dương", "0988777666", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Đường trắng", null, "kg", 25000, null, 18000, 100, 10, true, null, "Gia vị"))).Data!;

        var d1 = new DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc);
        var d2 = new DateTime(2026, 3, 15, 10, 0, 0, DateTimeKind.Utc);
        var d3 = new DateTime(2026, 4, 2, 10, 0, 0, DateTimeKind.Utc);

        // Sales: Paid, Partially paid, Unpaid, Voided
        var sPaid = (await business.CreateSaleAsync(tenantId, "s-paid", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 2, 25000)], PaymentAmount: 50000, SoldAt: d1))).Data!;
        var sPartial = (await business.CreateSaleAsync(tenantId, "s-partial", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 2, 25000)], PaymentAmount: 20000, SoldAt: d2))).Data!;
        var sUnpaid = (await business.CreateSaleAsync(tenantId, "s-unpaid", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 2, 25000)], PaymentAmount: 0, SoldAt: d3))).Data!;
        var sVoided = (await business.CreateSaleAsync(tenantId, "s-void", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 1, 25000)], PaymentAmount: 0, SoldAt: d2))).Data!;
        await business.VoidSaleAsync(tenantId, sVoided.Id);

        var unpaidSales = await business.GetSalesAsync(tenantId, null, null, null, null, "Posted", "Unpaid");
        Assert.True(unpaidSales.Success);
        Assert.Single(unpaidSales.Data!);
        Assert.Equal(sUnpaid.Id, unpaidSales.Data![0].Id);

        var partialSalesPaged = await business.GetSalesPagedAsync(tenantId, null, null, d1, d2, 1, 10, "Posted", "Partially paid");
        Assert.True(partialSalesPaged.Success);
        Assert.Equal(1, partialSalesPaged.Data!.TotalCount);
        Assert.Equal(sPartial.Id, partialSalesPaged.Data.Items[0].Id);

        var voidedSales = await business.GetSalesAsync(tenantId, null, null, null, null, "Voided", null);
        Assert.True(voidedSales.Success);
        Assert.Single(voidedSales.Data!);
        Assert.Equal(sVoided.Id, voidedSales.Data![0].Id);

        // Purchases: Paid, Partially paid, Unpaid
        var pPaid = (await business.CreatePurchaseAsync(tenantId, "p-paid", new CreatePurchaseRequest(
            supplier.Id, [new CreatePurchaseItemRequest("Đường trắng", "kg", 10, 18000, product.Id)], PaymentAmount: 180000, PurchasedAt: d1))).Data!;
        var pPartial = (await business.CreatePurchaseAsync(tenantId, "p-partial", new CreatePurchaseRequest(
            supplier.Id, [new CreatePurchaseItemRequest("Đường trắng", "kg", 10, 18000, product.Id)], PaymentAmount: 50000, PurchasedAt: d2))).Data!;
        var pUnpaid = (await business.CreatePurchaseAsync(tenantId, "p-unpaid", new CreatePurchaseRequest(
            supplier.Id, [new CreatePurchaseItemRequest("Đường trắng", "kg", 10, 18000, product.Id)], PaymentAmount: 0, PurchasedAt: d3))).Data!;

        var paidPurchases = await business.GetPurchasesAsync(tenantId, null, null, d1, d2, "Posted", "Paid");
        Assert.True(paidPurchases.Success);
        Assert.Single(paidPurchases.Data!);
        Assert.Equal(pPaid.Id, paidPurchases.Data![0].Id);

        var unpaidPurchasesPaged = await business.GetPurchasesPagedAsync(tenantId, null, null, null, null, 1, 10, "Posted", "Unpaid");
        Assert.True(unpaidPurchasesPaged.Success);
        Assert.Equal(1, unpaidPurchasesPaged.Data!.TotalCount);
        Assert.Equal(pUnpaid.Id, unpaidPurchasesPaged.Data.Items[0].Id);

        var partialPurchases = await business.GetPurchasesAsync(tenantId, null, null, null, null, null, "partial");
        Assert.True(partialPurchases.Success);
        Assert.Single(partialPurchases.Data!);
        Assert.Equal(pPartial.Id, partialPurchases.Data![0].Id);
    }
}
