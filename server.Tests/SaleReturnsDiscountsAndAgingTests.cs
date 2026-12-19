using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class SaleReturnsDiscountsAndAgingTests
{
    private static (AppDbContext Db, BusinessService Business, Guid TenantId, Guid UserId) Setup(string acceptLanguage = "vi")
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Hải Sản Cô Ba",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = "VND",
            BusinessType = "retail",
            PlanType = "Business",
            Status = "Active"
        });
        db.Users.Add(new User
        {
            Id = userId,
            TenantId = tenantId,
            Email = "coba@example.test",
            Role = "TenantAdmin",
            IsActive = true,
            PreferredCurrency = "VND"
        });
        db.SaveChanges();

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.AcceptLanguage = acceptLanguage;
        var localizer = new AppLocalizer(new HttpContextAccessor { HttpContext = httpContext });
        return (db, new BusinessService(db, localizer), tenantId, userId);
    }

    [Fact]
    public async Task CreateSaleAsync_AppliesDiscountAndValidatesVndScaleAndBounds()
    {
        var (db, business, tenantId, _) = Setup("vi");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Chị Lan", "0901234567", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Mực ống tươi", null, "kg", 280000, null, 200000, 20, 5, true))).Data!;

        var dueDate = DateTime.UtcNow.AddDays(14);
        var saleRes = await business.CreateSaleAsync(tenantId, "disc-ok-1", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 2, 280000)],
            PaymentAmount: 200000,
            PaymentMethod: "Cash",
            DiscountAmount: 60000,
            DueDate: dueDate));

        Assert.True(saleRes.Success);
        Assert.Equal(60000m, saleRes.Data!.DiscountAmount);
        Assert.Equal(500000m, saleRes.Data.TotalAmount);
        Assert.Equal(300000m, saleRes.Data.OutstandingBalance);
        Assert.NotNull(saleRes.Data.DueDate);

        var fractionalVnd = await business.CreateSaleAsync(tenantId, "disc-bad-vnd", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 1, 280000)],
            DiscountAmount: 100.5m));
        Assert.False(fractionalVnd.Success);
        Assert.Equal(400, fractionalVnd.StatusCode);
        Assert.Equal("sale_discount_invalid", fractionalVnd.ErrorCode);
        Assert.Contains("VND", fractionalVnd.Message);

        var tooLarge = await business.CreateSaleAsync(tenantId, "disc-too-big", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 1, 280000)],
            DiscountAmount: 280000m));
        Assert.False(tooLarge.Success);
        Assert.Equal(400, tooLarge.StatusCode);
        Assert.Equal("sale_discount_invalid", tooLarge.ErrorCode);
    }

    [Fact]
    public async Task CreateSaleReturnAsync_RestocksOptionalInventoryReducesBalanceRejectsOverReturnAndReplaysIdempotently()
    {
        var (db, business, tenantId, userId) = Setup("vi");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Chị Lan", "0901234567", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Tôm sú", null, "kg", 300000, null, 220000, 10, 2, true))).Data!;

        var sale = (await business.CreateSaleAsync(tenantId, "ret-sale-1", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 5, 300000)],
            PaymentAmount: 0,
            PaymentMethod: "Cash"))).Data!;
        var lineId = sale.Items.Single().Id;

        Assert.Equal(5m, (await business.GetProductAsync(tenantId, product.Id)).Data!.StockQuantity);

        // Return 1 kg with RestockInventory = true
        var ret1 = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "ret-key-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 1)],
            RestockInventory: true,
            Reason: "Khách đổi size"));
        Assert.True(ret1.Success);
        Assert.Equal(300000m, ret1.Data!.TotalReturnAmount);
        Assert.Equal(6m, (await business.GetProductAsync(tenantId, product.Id)).Data!.StockQuantity);

        var saleAfter1 = (await business.GetSaleAsync(tenantId, sale.Id)).Data!;
        Assert.Equal(300000m, saleAfter1.ReturnedAmount);
        Assert.Equal(1200000m, saleAfter1.OutstandingBalance);

        // Idempotent replay with identical key & payload
        var replay = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "ret-key-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 1)],
            RestockInventory: true,
            Reason: "Khách đổi size"));
        Assert.True(replay.Success);
        Assert.Equal(ret1.Data.Id, replay.Data!.Id);
        Assert.Equal(6m, (await business.GetProductAsync(tenantId, product.Id)).Data!.StockQuantity);

        // Conflicting payload with same key -> 409
        var conflict = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "ret-key-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 2)],
            RestockInventory: true,
            Reason: "Different"));
        Assert.False(conflict.Success);
        Assert.Equal(409, conflict.StatusCode);

        // Return 1 kg with RestockInventory = false -> stock stays 6, balance drops to 900,000
        var ret2 = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "ret-key-2", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 1)],
            RestockInventory: false,
            Reason: "Hàng hỏng"));
        Assert.True(ret2.Success);
        Assert.Equal(6m, (await business.GetProductAsync(tenantId, product.Id)).Data!.StockQuantity);
        Assert.Equal(900000m, (await business.GetSaleAsync(tenantId, sale.Id)).Data!.OutstandingBalance);

        // Over-return (only 3 left returnable, request 4) -> localized Vietnamese 400
        var overReturn = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "ret-key-3", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 4)],
            RestockInventory: true));
        Assert.False(overReturn.Success);
        Assert.Equal(400, overReturn.StatusCode);
        Assert.Equal("sale_return_qty_exceeds_returnable", overReturn.ErrorCode);
        Assert.Contains("3", overReturn.Message);
    }

    [Fact]
    public async Task GetDebtAgingReportAsync_Computes30_60_90DayBucketsFromDueDateOrSoldAt()
    {
        var (db, business, tenantId, _) = Setup("vi");
        await using var _ = db;

        var c1 = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Khách A", null, null, null, null))).Data!;
        var c2 = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Khách B", null, null, null, null))).Data!;
        var prod = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Cá thu", null, "kg", 100000, null, 70000, 100, 5, true))).Data!;
        var now = DateTime.UtcNow;

        // Current (DueDate in +5 days) -> 100,000
        await business.CreateSaleAsync(tenantId, "age-curr", new CreateSaleRequest(
            c1.Id, [new CreateSaleItemRequest(prod.Id, 1, 100000)], 0, "Cash", SoldAt: now.AddDays(-10), DueDate: now.AddDays(5)));

        // 1-30 days overdue (DueDate -15 days) -> 200,000
        await business.CreateSaleAsync(tenantId, "age-15", new CreateSaleRequest(
            c1.Id, [new CreateSaleItemRequest(prod.Id, 2, 100000)], 0, "Cash", SoldAt: now.AddDays(-20), DueDate: now.AddDays(-15)));

        // 31-60 days overdue (DueDate -45 days) -> 300,000
        await business.CreateSaleAsync(tenantId, "age-45", new CreateSaleRequest(
            c2.Id, [new CreateSaleItemRequest(prod.Id, 3, 100000)], 0, "Cash", SoldAt: now.AddDays(-50), DueDate: now.AddDays(-45)));

        // 61-90 days overdue (DueDate -75 days) -> 400,000
        await business.CreateSaleAsync(tenantId, "age-75", new CreateSaleRequest(
            c2.Id, [new CreateSaleItemRequest(prod.Id, 4, 100000)], 0, "Cash", SoldAt: now.AddDays(-80), DueDate: now.AddDays(-75)));

        // >90 days overdue (no DueDate, SoldAt -100 days) -> 500,000
        await business.CreateSaleAsync(tenantId, "age-100", new CreateSaleRequest(
            c2.Id, [new CreateSaleItemRequest(prod.Id, 5, 100000)], 0, "Cash", SoldAt: now.AddDays(-100)));

        var agingRes = await business.GetDebtAgingReportAsync(tenantId);
        Assert.True(agingRes.Success);
        var report = agingRes.Data!;
        Assert.Equal(1500000m, report.TotalReceivables);
        Assert.Equal(1400000m, report.TotalOverdue);
        Assert.Equal(100000m, report.Buckets.Single(b => b.Key == "current").Amount);
        Assert.Equal(200000m, report.Buckets.Single(b => b.Key == "days_1_30").Amount);
        Assert.Equal(300000m, report.Buckets.Single(b => b.Key == "days_31_60").Amount);
        Assert.Equal(400000m, report.Buckets.Single(b => b.Key == "days_61_90").Amount);
        Assert.Equal(500000m, report.Buckets.Single(b => b.Key == "over_90").Amount);
        Assert.Equal("Khách B", report.TopOverdueCustomers.First().CustomerName);
    }
}
