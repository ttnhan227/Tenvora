using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Tenvora.Api.Controllers;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class SupplierParityTests
{
    private sealed class DummyHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private static AppDbContext CreateDb() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static (AppDbContext Db, BusinessService Business, AiActionService Actions, Guid TenantId, Guid UserId) Setup(string currency = "VND", string acceptLanguage = "vi")
    {
        var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Tiệm Hải Sản Cô Ba",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = currency,
            BusinessType = "retail",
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
            PreferredCurrency = currency
        });
        db.SaveChanges();

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.AcceptLanguage = acceptLanguage;
        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var localizer = new AppLocalizer(accessor);
        var business = new BusinessService(db, localizer);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AI_PROVIDER_API_KEY"] = ""
        }).Build();
        var parser = new AiAssistantService(db, business, configuration, new DummyHttpClientFactory(), NullLogger<AiAssistantService>.Instance);
        var actions = new AiActionService(db, parser, business, accessor);
        return (db, business, actions, tenantId, userId);
    }

    [Fact]
    public async Task GetSupplierStatementAsync_ComputesBalancesDateRangeAndEnforcesTenantIsolation()
    {
        var (db, business, _, tenantId, _) = Setup();
        await using var _ = db;

        var supplier = (await business.CreateSupplierAsync(tenantId, new CreateSupplierRequest("Kho Hải Sản Miền Tây", "0901234567", null, null, null))).Data!;

        var novDate = new DateTime(2026, 11, 5, 9, 0, 0, DateTimeKind.Utc);
        var decDate = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var payDate = new DateTime(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc);

        var p1 = await business.CreatePurchaseAsync(tenantId, "pur-stmt-1", new CreatePurchaseRequest(
            supplier.Id,
            [new CreatePurchaseItemRequest("Tôm sú", "kg", 10, 200000)],
            500000, "Cash", "Đợt 1", novDate));
        Assert.True(p1.Success);

        var p2 = await business.CreatePurchaseAsync(tenantId, "pur-stmt-2", new CreatePurchaseRequest(
            supplier.Id,
            [new CreatePurchaseItemRequest("Cá thu", "kg", 5, 160000)],
            0, "Bank", "Đợt 2", decDate));
        Assert.True(p2.Success);

        var pay = await business.RecordSupplierAccountPaymentAsync(tenantId, supplier.Id, "sup-pay-1",
            new RecordSupplierAccountPaymentRequest(1000000, "Bank", "CK-01", "Trả đợt 1", payDate));
        Assert.True(pay.Success);

        var full = await business.GetSupplierStatementAsync(tenantId, supplier.Id, null, null);
        Assert.True(full.Success);
        Assert.Equal(0m, full.Data!.OpeningBalance);
        Assert.Equal(2800000m, full.Data.TotalDebits);
        Assert.Equal(1500000m, full.Data.TotalCredits);
        Assert.Equal(1300000m, full.Data.ClosingBalance);
        Assert.Equal(4, full.Data.Entries.Count);

        var decOnly = await business.GetSupplierStatementAsync(tenantId, supplier.Id,
            new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));
        Assert.True(decOnly.Success);
        Assert.Equal(1500000m, decOnly.Data!.OpeningBalance);
        Assert.Equal(800000m, decOnly.Data.TotalDebits);
        Assert.Equal(1000000m, decOnly.Data.TotalCredits);
        Assert.Equal(1300000m, decOnly.Data.ClosingBalance);
        Assert.Equal(2, decOnly.Data.Entries.Count);

        var otherTenant = await business.GetSupplierStatementAsync(Guid.NewGuid(), supplier.Id, null, null);
        Assert.False(otherTenant.Success);
        Assert.Equal(404, otherTenant.StatusCode);
        Assert.Contains("nhà cung cấp", otherTenant.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreatePurchaseAsync_RejectsProductWithMismatchedCurrency()
    {
        var (db, business, _, tenantId, _) = Setup(currency: "VND", acceptLanguage: "vi");
        await using var _ = db;

        var supplier = (await business.CreateSupplierAsync(tenantId, new CreateSupplierRequest("NCC A", null, null, null, null))).Data!;
        var usdProduct = new Product
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = "Imported Salmon",
            Unit = "kg",
            DefaultPrice = 25m,
            CostPrice = 15m,
            StockQuantity = 0m,
            TrackInventory = true,
            IsActive = true,
            Currency = "USD",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.Products.Add(usdProduct);
        await db.SaveChangesAsync();

        var result = await business.CreatePurchaseAsync(tenantId, "pur-curr-mismatch", new CreatePurchaseRequest(
            supplier.Id,
            [new CreatePurchaseItemRequest(usdProduct.Name, usdProduct.Unit, 2, 150000, usdProduct.Id)],
            0, "Cash", null, DateTime.UtcNow));

        Assert.False(result.Success);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("purchase_currency_mismatch", result.ErrorCode);
    }

    [Fact]
    public async Task AiActionService_MultiSaleCustomerDebtPayment_AllocatesViaAccountPaymentAndSupportsUndo()
    {
        var (db, business, actions, tenantId, userId) = Setup(currency: "VND", acceptLanguage: "en");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Minh", "0909888777", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Gạo ST25", null, "bao", 200000, null, 150000, 50, 5, true))).Data!;

        var s1 = await business.CreateSaleAsync(tenantId, "ai-ms-1", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 1, 200000)], 0, "Cash", null, DateTime.UtcNow.AddDays(-2)));
        var s2 = await business.CreateSaleAsync(tenantId, "ai-ms-2", new CreateSaleRequest(
            customer.Id, [new CreateSaleItemRequest(product.Id, 1, 200000)], 0, "Cash", null, DateTime.UtcNow.AddDays(-1)));
        Assert.True(s1.Success && s2.Success);

        var proposal = await actions.ProposeAsync(tenantId, userId, new AiProposeActionRequest("Anh Minh just paid 300000", null), "TenantAdmin", CancellationToken.None);
        Assert.True(proposal.Success);
        Assert.True(proposal.Data!.RequiresConfirmation);
        Assert.NotNull(proposal.Data.ActionId);

        var execution = await actions.ConfirmAsync(tenantId, userId, proposal.Data.ActionId!.Value, true, "TenantAdmin", CancellationToken.None);
        Assert.True(execution.Success);
        Assert.Equal("PaymentBatch", execution.Data!.RecordType);
        Assert.Equal(400000m, execution.Data.PreviousBalance);
        Assert.Equal(100000m, execution.Data.NewBalance);

        var detailAfter = await business.GetCustomerAsync(tenantId, customer.Id);
        Assert.Equal(100000m, detailAfter.Data!.Customer.OutstandingBalance);

        var undo = await actions.UndoAsync(tenantId, userId, proposal.Data.ActionId.Value, "TenantAdmin", CancellationToken.None);
        Assert.True(undo.Success);

        var detailUndone = await business.GetCustomerAsync(tenantId, customer.Id);
        Assert.Equal(400000m, detailUndone.Data!.Customer.OutstandingBalance);
    }

    [Fact]
    public void SuppliersController_RecordAccountPayment_HasPaymentsRateLimitAttribute()
    {
        var method = typeof(SuppliersController).GetMethod(nameof(SuppliersController.RecordAccountPayment));
        Assert.NotNull(method);
        var attr = method!.GetCustomAttribute<EnableRateLimitingAttribute>();
        Assert.NotNull(attr);
        Assert.Equal("payments-rate-limit", attr!.PolicyName);
    }
}
