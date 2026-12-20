using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class ScalingConcurrencyAndUndoTests
{
    private static (AppDbContext Db, BusinessService Business, AiActionService AiActions, Guid TenantId, Guid UserId) Setup(string acceptLanguage = "vi")
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Cửa Hàng Bình Minh",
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
            Email = "owner@binhminh.test",
            Role = "TenantAdmin",
            IsActive = true,
            PreferredCurrency = "VND"
        });
        db.SaveChanges();

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.AcceptLanguage = acceptLanguage;
        var httpAccessor = new HttpContextAccessor { HttpContext = httpContext };
        var localizer = new AppLocalizer(httpAccessor);
        var business = new BusinessService(db, localizer);
        var aiActions = new AiActionService(db, null!, business, httpAccessor, null, localizer);
        return (db, business, aiActions, tenantId, userId);
    }

    [Fact]
    public async Task DashboardAndPartyProjections_PreserveParityAcrossVoidsReversalsDiscountsAndReturns()
    {
        var (db, business, _, tenantId, userId) = Setup("vi");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Chị Lan", "0901112233", null, null, null))).Data!;
        var supplier = (await business.CreateSupplierAsync(tenantId, new CreateSupplierRequest("NCC Miền Tây", "0909888777", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Gạo ST25", "GAO-25", "kg", 30000, null, 20000, 100, 10, true))).Data!;

        // Sale 1: 10 kg * 30k = 300k, discount 20k -> TotalAmount 280k, paid 100k, then return 2 kg (prorated 56k) -> net 224k, outstanding 124k
        var sale1 = (await business.CreateSaleAsync(tenantId, "proj-s1", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 10, 30000)],
            PaymentAmount: 100000, PaymentMethod: "Cash", DiscountAmount: 20000))).Data!;
        var ret1 = await business.CreateSaleReturnAsync(tenantId, sale1.Id, userId, "proj-ret1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(sale1.Items[0].Id, 2)], RestockInventory: true, Reason: "Khách đổi"));
        Assert.True(ret1.Success);

        // Sale 2: 5 kg * 30k = 150k, paid 50k then payment reversed -> net 150k, paid 0, outstanding 150k
        var sale2 = (await business.CreateSaleAsync(tenantId, "proj-s2", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 5, 30000)],
            PaymentAmount: 50000, PaymentMethod: "Cash"))).Data!;
        var revSalePay = await business.ReverseSalePaymentAsync(tenantId, sale2.Id, sale2.Payments[0].Id, userId, new ReversePaymentRequest("Ghi nhầm"));
        Assert.True(revSalePay.Success);

        // Sale 3: Voided sale (must be excluded completely)
        var sale3 = (await business.CreateSaleAsync(tenantId, "proj-s3", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 4, 30000)],
            PaymentAmount: 120000, PaymentMethod: "Cash"))).Data!;
        await business.VoidSaleAsync(tenantId, sale3.Id, userId, new VoidSaleRequest(true, "Hủy đơn"));

        // Purchase 1: 20 kg * 20k = 400k, paid 150k -> outstanding 250k
        var pur1 = (await business.CreatePurchaseAsync(tenantId, "proj-p1", new CreatePurchaseRequest(
            supplier.Id, [new CreatePurchaseItemRequest("Gạo ST25", "kg", 20, 20000, product.Id)],
            PaymentAmount: 150000, PaymentMethod: "Transfer"))).Data!;
        Assert.NotNull(pur1);

        // Purchase 2: 10 kg * 20k = 200k, paid 50k then reversed -> outstanding 200k
        var pur2 = (await business.CreatePurchaseAsync(tenantId, "proj-p2", new CreatePurchaseRequest(
            supplier.Id, [new CreatePurchaseItemRequest("Gạo ST25", "kg", 10, 20000, product.Id)],
            PaymentAmount: 50000, PaymentMethod: "Cash"))).Data!;
        await business.ReversePurchasePaymentAsync(tenantId, pur2.Id, pur2.Payments[0].Id, userId, new ReversePaymentRequest("Nhập sai"));

        // Purchase 3: Voided purchase (must be excluded completely)
        var pur3 = (await business.CreatePurchaseAsync(tenantId, "proj-p3", new CreatePurchaseRequest(
            supplier.Id, [new CreatePurchaseItemRequest("Gạo ST25", "kg", 5, 20000, product.Id)],
            PaymentAmount: 100000, PaymentMethod: "Cash"))).Data!;
        await business.VoidPurchaseAsync(tenantId, pur3.Id, userId, new VoidPurchaseRequest(true, "Hủy nhập"));

        // Expense: 30k
        await business.CreateBusinessExpenseAsync(tenantId, "proj-exp1", new CreateBusinessExpenseRequest("Điện nước", 30000));

        // Verify Customer projections (unpaged & paged)
        var customers = (await business.GetCustomersAsync(tenantId, null, "Active", true, "balance_desc")).Data!;
        var customersPaged = (await business.GetCustomersPagedAsync(tenantId, null, "Active", 1, 20, true, "balance_desc")).Data!;
        Assert.Single(customers);
        Assert.Equal(374000m, customers[0].TotalSales); // 224k + 150k
        Assert.Equal(100000m, customers[0].TotalPaid);  // 100k (reversed 50k & voided 120k excluded)
        Assert.Equal(274000m, customers[0].OutstandingBalance);
        Assert.Equal(2, customers[0].SalesCount);
        Assert.Equal(274000m, customersPaged.TotalOutstanding);

        // Verify Supplier projections (unpaged & paged)
        var suppliers = (await business.GetSuppliersAsync(tenantId, null, "Active", true, "balance_desc")).Data!;
        var suppliersPaged = (await business.GetSuppliersPagedAsync(tenantId, null, "Active", 1, 20, true, "balance_desc")).Data!;
        Assert.Single(suppliers);
        Assert.Equal(600000m, suppliers[0].TotalPurchases); // 400k + 200k
        Assert.Equal(150000m, suppliers[0].TotalPaid);
        Assert.Equal(450000m, suppliers[0].OutstandingBalance);
        Assert.Equal(2, suppliers[0].PurchaseCount);
        Assert.Equal(450000m, suppliersPaged.TotalOutstanding);

        // Verify Dashboard SQL projections match customer/supplier totals identically
        var dashboard = (await business.GetDashboardAsync(tenantId, "today")).Data!;
        Assert.Equal(374000m, dashboard.PeriodSales);
        Assert.Equal(100000m, dashboard.PeriodPayments);
        Assert.Equal(600000m, dashboard.PeriodPurchases);
        Assert.Equal(150000m, dashboard.PeriodSupplierPayments);
        Assert.Equal(30000m, dashboard.PeriodExpenses);
        Assert.Equal(274000m, dashboard.OutstandingCustomers);
        Assert.Equal(450000m, dashboard.OutstandingSuppliers);
        Assert.Single(dashboard.UnpaidCustomers);
        Assert.Equal(274000m, dashboard.UnpaidCustomers[0].OutstandingBalance);
        Assert.Single(dashboard.UnpaidSuppliers);
        Assert.Equal(450000m, dashboard.UnpaidSuppliers[0].OutstandingBalance);
    }

    [Fact]
    public async Task MasterDataUpdates_EnforceOptimisticConcurrencyWithLocalized409AndRemainBackwardsCompatible()
    {
        var (db, business, _, tenantId, _) = Setup("vi");
        await using var _ = db;

        // Product concurrency
        var prod = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Cà phê", "CF-1", "kg", 200000))).Data!;
        Assert.NotNull(prod.UpdatedAt);

        var prodUpdate1 = await business.UpdateProductAsync(tenantId, prod.Id, new UpdateProductRequest(
            "Cà phê Robusta", "CF-1", "kg", 210000, ExpectedUpdatedAtUtc: prod.UpdatedAt));
        Assert.True(prodUpdate1.Success);
        Assert.True(prodUpdate1.Data!.UpdatedAt > prod.UpdatedAt);

        var staleProd = await business.UpdateProductAsync(tenantId, prod.Id, new UpdateProductRequest(
            "Cà phê Cũ", "CF-1", "kg", 190000, ExpectedUpdatedAtUtc: prod.UpdatedAt));
        Assert.False(staleProd.Success);
        Assert.Equal(409, staleProd.StatusCode);
        Assert.Equal("concurrency_conflict", staleProd.ErrorCode);
        Assert.Contains("Bản ghi", staleProd.Message);

        // Backwards-compatible update when ExpectedUpdatedAtUtc is omitted
        var compatProd = await business.UpdateProductAsync(tenantId, prod.Id, new UpdateProductRequest(
            "Cà phê Arabica", "CF-1", "kg", 220000));
        Assert.True(compatProd.Success);

        // Customer concurrency
        var cust = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Hùng", "0901234567", null, null, null))).Data!;
        var custUpdate1 = await business.UpdateCustomerAsync(tenantId, cust.Id, new UpdateBusinessCustomerRequest(
            "Anh Hùng VIP", "0901234567", null, null, null, "Active", cust.UpdatedAt));
        Assert.True(custUpdate1.Success);

        var staleCust = await business.UpdateCustomerAsync(tenantId, cust.Id, new UpdateBusinessCustomerRequest(
            "Anh Hùng Cũ", "0901234567", null, null, null, "Active", cust.UpdatedAt));
        Assert.False(staleCust.Success);
        Assert.Equal(409, staleCust.StatusCode);
        Assert.Equal("concurrency_conflict", staleCust.ErrorCode);

        // Supplier concurrency (verify English locale too)
        var (dbEn, businessEn, _, tenantEn, _) = Setup("en");
        await using var _en = dbEn;
        var sup = (await businessEn.CreateSupplierAsync(tenantEn, new CreateSupplierRequest("Delta Supply"))).Data!;
        var supUpdate1 = await businessEn.UpdateSupplierAsync(tenantEn, sup.Id, new UpdateSupplierRequest(
            "Delta Supply Co", ExpectedUpdatedAtUtc: sup.UpdatedAt));
        Assert.True(supUpdate1.Success);

        var staleSup = await businessEn.UpdateSupplierAsync(tenantEn, sup.Id, new UpdateSupplierRequest(
            "Stale Name", ExpectedUpdatedAtUtc: sup.UpdatedAt));
        Assert.False(staleSup.Success);
        Assert.Equal(409, staleSup.StatusCode);
        Assert.Equal("concurrency_conflict", staleSup.ErrorCode);
        Assert.Contains("updated by another session", staleSup.Message);
    }

    [Fact]
    public async Task AiActionUndo_RejectsReadOnlyRoleCleanly()
    {
        var (db, _, aiActions, tenantId, userId) = Setup("en");
        await using var _ = db;

        var action = new AiAction
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = userId,
            Intent = "create_customer",
            RiskLevel = "Low",
            Status = AiActionStatuses.Executed,
            SourceText = "Create customer Bob",
            PayloadJson = "{}",
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            ExecutedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddMinutes(15)
        };
        db.AiActions.Add(action);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await aiActions.UndoAsync(tenantId, userId, action.Id, userRole: "ReadOnly", ct: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Equal("UNAUTHORIZED_EXECUTE", result.ErrorCode);
        var stored = await db.AiActions.AsNoTracking().FirstAsync(a => a.Id == action.Id, TestContext.Current.CancellationToken);
        Assert.Equal(AiActionStatuses.Executed, stored.Status);
    }
}
