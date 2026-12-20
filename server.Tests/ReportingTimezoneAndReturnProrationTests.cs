using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class ReportingTimezoneAndReturnProrationTests
{
    private static (AppDbContext Db, BusinessService Business, Guid TenantId, Guid UserId) Setup(
        string baseCurrency = "VND",
        string? timeZoneId = null,
        string acceptLanguage = "en")
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Tiệm Cô Ba",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = baseCurrency,
            TimeZoneId = timeZoneId,
            PlanType = "Business",
            Status = "Active"
        });
        db.Users.Add(new User
        {
            Id = userId,
            TenantId = tenantId,
            Email = "owner@example.test",
            Role = "TenantAdmin",
            IsActive = true,
            PreferredCurrency = baseCurrency
        });
        db.SaveChanges();

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.AcceptLanguage = acceptLanguage;
        var localizer = new AppLocalizer(new HttpContextAccessor { HttpContext = httpContext });
        return (db, new BusinessService(db, localizer), tenantId, userId);
    }

    [Fact]
    public async Task CreateSaleReturnAsync_OnMultiItemDiscountedSale_ProratesReturnAndAbsorbsRemainder()
    {
        var (db, business, tenantId, userId) = Setup("VND", "Asia/Ho_Chi_Minh");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Nam", null, null, null, null))).Data!;
        var p1 = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Coffee", null, "kg", 200000, null, 120000, 20, 2, true))).Data!;
        var p2 = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Tea", null, "kg", 100000, null, 60000, 20, 2, true))).Data!;

        // Subtotal = 2*200,000 + 1*100,000 = 500,000; Discount = 100,000 (20%); Total = 400,000
        var sale = (await business.CreateSaleAsync(tenantId, "disc-ret-sale", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(p1.Id, 2, 200000), new CreateSaleItemRequest(p2.Id, 1, 100000)],
            PaymentAmount: 0,
            PaymentMethod: "Cash",
            DiscountAmount: 100000))).Data!;

        var line1 = sale.Items.Single(i => i.ProductId == p1.Id);
        var line2 = sale.Items.Single(i => i.ProductId == p2.Id);

        // Return 1 kg of p1 (200k raw -> 160k prorated) and 1 kg of p2 (100k raw -> 80k prorated) = 240,000
        var ret1 = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "disc-ret-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(line1.Id, 1), new CreateSaleReturnItemRequest(line2.Id, 1)],
            RestockInventory: true,
            Reason: "Partial discounted return"));

        Assert.True(ret1.Success, ret1.Message);
        Assert.Equal(240000m, ret1.Data!.TotalReturnAmount);
        Assert.Equal(ret1.Data.TotalReturnAmount, ret1.Data.Items.Sum(i => i.LineTotal));
        Assert.Equal(160000m, ret1.Data.Items.Single(i => i.SaleItemId == line1.Id).LineTotal);
        Assert.Equal(80000m, ret1.Data.Items.Single(i => i.SaleItemId == line2.Id).LineTotal);

        // Return remaining 1 kg of p1 -> absorbs any remainder cleanly so total returned == sale total (400,000)
        var ret2 = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "disc-ret-2", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(line1.Id, 1)],
            RestockInventory: true,
            Reason: "Remaining return"));

        Assert.True(ret2.Success, ret2.Message);
        Assert.Equal(160000m, ret2.Data!.TotalReturnAmount);
        Assert.Equal(ret2.Data.TotalReturnAmount, ret2.Data.Items.Sum(i => i.LineTotal));

        var updatedSale = (await business.GetSaleAsync(tenantId, sale.Id)).Data!;
        Assert.Equal(400000m, updatedSale.ReturnedAmount);
        Assert.Equal(0m, updatedSale.OutstandingBalance);
    }

    [Fact]
    public async Task CorrectSaleAsync_PreservesDiscountAmountAndDueDate()
    {
        var (db, business, tenantId, userId) = Setup("VND", "Asia/Ho_Chi_Minh");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Chị Lan", null, null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Rice", null, "bag", 300000, null, 220000, 10, 2, true))).Data!;
        var originalDueDate = DateTime.UtcNow.Date.AddDays(14);

        var original = (await business.CreateSaleAsync(tenantId, "corr-orig", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 2, 300000)],
            PaymentAmount: 0,
            PaymentMethod: "Cash",
            DiscountAmount: 50000,
            DueDate: originalDueDate))).Data!;

        var newDueDate = DateTime.UtcNow.Date.AddDays(21);
        var corrected = await business.CorrectSaleAsync(tenantId, original.Id, userId, "corr-new", new CorrectSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 3, 300000)],
            PaymentAmount: 0,
            PaymentMethod: "Cash",
            Notes: "Adjusted quantity",
            DiscountAmount: 50000,
            DueDate: newDueDate));

        Assert.True(corrected.Success, corrected.Message);
        Assert.Equal(50000m, corrected.Data!.DiscountAmount);
        Assert.Equal(850000m, corrected.Data.TotalAmount);
        Assert.NotNull(corrected.Data.DueDate);
        Assert.Equal(newDueDate.Date, corrected.Data.DueDate!.Value.Date);
    }

    [Fact]
    public async Task OmniSearchAsync_SubtractsReturnedAmountFromCustomerDebt()
    {
        var (db, business, tenantId, userId) = Setup("VND", "Asia/Ho_Chi_Minh");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Huy", "0909888777", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Milk", null, "box", 100000, null, 70000, 20, 2, true))).Data!;

        var sale = (await business.CreateSaleAsync(tenantId, "search-ret-sale", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 5, 100000)],
            PaymentAmount: 100000,
            PaymentMethod: "Cash"))).Data!;

        await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "search-ret-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(sale.Items.Single().Id, 2)],
            RestockInventory: true));

        var search = await business.OmniSearchAsync(tenantId, "Anh Huy", 10, TestContext.Current.CancellationToken);
        Assert.True(search.Success, search.Message);
        var found = Assert.Single(search.Data!.Customers);
        // Total 500k - Returned 200k - Paid 100k = 200k debt
        Assert.Equal(200000m, found.TotalDebt);
    }

    [Fact]
    public async Task GetDashboardAsync_RespectsVietnamTimezoneDayBoundary()
    {
        var vnTz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        var (dbVn, businessVn, tenantVn, _) = Setup("VND", "Asia/Ho_Chi_Minh");
        var (dbUtc, businessUtc, tenantUtc, _) = Setup("USD", "UTC");
        await using var _1 = dbVn;
        await using var _2 = dbUtc;

        var cVn = (await businessVn.CreateCustomerAsync(tenantVn, new CreateBusinessCustomerRequest("Khách VN", null, null, null, null))).Data!;
        var pVn = (await businessVn.CreateProductAsync(tenantVn, new CreateProductRequest("Hàng VN", null, "cái", 100000, null, 60000, 10, 1, true))).Data!;

        var cUtc = (await businessUtc.CreateCustomerAsync(tenantUtc, new CreateBusinessCustomerRequest("Customer UTC", null, null, null, null))).Data!;
        var pUtc = (await businessUtc.CreateProductAsync(tenantUtc, new CreateProductRequest("Item UTC", null, "item", 100, null, 60, 10, 1, true))).Data!;

        // 18:00 UTC on 2026-12-10 == 01:00 AM on 2026-12-11 in Asia/Ho_Chi_Minh (UTC+7)
        var soldAtUtc = new DateTime(2026, 12, 10, 18, 0, 0, DateTimeKind.Utc);
        await businessVn.CreateSaleAsync(tenantVn, "tz-vn-1", new CreateSaleRequest(
            cVn.Id, [new CreateSaleItemRequest(pVn.Id, 1, 100000)], 0, "Cash", SoldAt: soldAtUtc));
        await businessUtc.CreateSaleAsync(tenantUtc, "tz-utc-1", new CreateSaleRequest(
            cUtc.Id, [new CreateSaleItemRequest(pUtc.Id, 1, 100)], 0, "Cash", SoldAt: soldAtUtc));

        var dec11 = new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc);
        var dec10 = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);

        // In Vietnam (UTC+7), the 18:00 UTC sale belongs to Dec 11, NOT Dec 10
        var vnDec10 = (await businessVn.GetDashboardAsync(tenantVn, "custom", dec10, dec10)).Data!;
        var vnDec11 = (await businessVn.GetDashboardAsync(tenantVn, "custom", dec11, dec11)).Data!;
        Assert.Equal(0m, vnDec10.PeriodSales);
        Assert.Equal(100000m, vnDec11.PeriodSales);

        // In UTC, the same 18:00 UTC sale belongs to Dec 10, NOT Dec 11
        var utcDec10 = (await businessUtc.GetDashboardAsync(tenantUtc, "custom", dec10, dec10)).Data!;
        var utcDec11 = (await businessUtc.GetDashboardAsync(tenantUtc, "custom", dec11, dec11)).Data!;
        Assert.Equal(100m, utcDec10.PeriodSales);
        Assert.Equal(0m, utcDec11.PeriodSales);

        Assert.Equal(TimeSpan.FromHours(7), vnTz.BaseUtcOffset);
    }

    [Fact]
    public async Task GetDashboardAsync_ComputesGrossProfitAndInventoryValuation()
    {
        var (db, business, tenantId, _) = Setup("VND", "Asia/Ho_Chi_Minh");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Khoa", null, null, null, null))).Data!;
        // Tracked active product: 10 units @ 50,000 cost = 500,000 initially; after selling 2 -> 8 units * 50,000 = 400,000
        var tracked = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Oil", null, "bottle", 120000, null, 50000, 10, 2, true))).Data!;
        // Untracked service product must NOT inflate inventory valuation
        await business.CreateProductAsync(tenantId, new CreateProductRequest("Delivery", null, "trip", 30000, CostPrice: 10000, StockQuantity: 0, TrackInventory: false));

        await business.CreateSaleAsync(tenantId, "val-sale-1", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(tracked.Id, 2, 120000)], 0, "Cash"));

        await business.CreateBusinessExpenseAsync(tenantId, "val-exp-1", new CreateBusinessExpenseRequest("Rent", 40000));

        var dash = (await business.GetDashboardAsync(tenantId, "month")).Data!;
        Assert.Equal(240000m, dash.PeriodSales);
        Assert.Equal(100000m, dash.PeriodCogs);
        Assert.Equal(140000m, dash.PeriodGrossProfit);
        Assert.Equal(100000m, dash.PeriodNetProfit);
        Assert.Equal(400000m, dash.InventoryValuation);
    }
}
