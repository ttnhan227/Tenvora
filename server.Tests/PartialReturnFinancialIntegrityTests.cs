using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Repositories;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class PartialReturnFinancialIntegrityTests
{
    private static (AppDbContext Db, BusinessService Business, AuthService Auth, Guid TenantId, Guid UserId) Setup(
        string acceptLanguage = "en",
        string baseCurrency = "VND")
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
            BaseCurrency = baseCurrency,
            BusinessType = "retail",
            OnboardingCompleted = true,
            PlanType = "Business",
            Status = "Active"
        });
        db.Users.Add(new User
        {
            Id = userId,
            TenantId = tenantId,
            Email = "coba@example.test",
            PasswordHash = "hash",
            Role = "TenantAdmin",
            IsActive = true,
            PreferredCurrency = baseCurrency
        });
        db.SaveChanges();

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.AcceptLanguage = acceptLanguage;
        var localizer = new AppLocalizer(new HttpContextAccessor { HttpContext = httpContext });

        var tokenService = new TokenService(Options.Create(new JwtSettings
        {
            Secret = "test-secret-that-is-at-least-32-characters-long-12345",
            Issuer = "Tenvora",
            Audience = "Tenvora",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        }));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["GoogleAuth:ClientId"] = "test-client-id"
        }).Build();

        var auth = new AuthService(
            db,
            new UserRepository(db),
            new TenantRepository(db),
            new RefreshTokenRepository(db),
            tokenService,
            new TestGoogleAuthValidator(),
            config,
            NullLogger<AuthService>.Instance,
            localizer);

        return (db, new BusinessService(db, localizer), auth, tenantId, userId);
    }

    [Fact]
    public async Task RecordPaymentAsync_AfterPartialReturn_RejectsOriginalTotalAndAcceptsPostReturnBalance()
    {
        var (db, business, _, tenantId, userId) = Setup("en");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Minh", "0901112223", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Cá hồi", null, "kg", 250000, null, 180000, 20, 2, true))).Data!;

        // Sale of 4 kg @ 250,000 = 1,000,000 VND (unpaid)
        var sale = (await business.CreateSaleAsync(tenantId, "pay-ret-sale-1", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 4, 250000)],
            PaymentAmount: 0,
            PaymentMethod: "Cash"))).Data!;
        var lineId = sale.Items.Single().Id;

        // Partial return of 1 kg = 250,000 VND -> remaining balance is 750,000 VND
        var ret = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "pay-ret-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 1)],
            RestockInventory: true,
            Reason: "Customer changed mind"));
        Assert.True(ret.Success);

        // Attempting to pay original 1,000,000 VND must fail with localized 400 overpayment error
        var overpayment = await business.RecordPaymentAsync(tenantId, sale.Id, "pay-over-1", new RecordBusinessPaymentRequest(1000000, "Cash", null, null));
        Assert.False(overpayment.Success);
        Assert.Equal(400, overpayment.StatusCode);
        Assert.Equal("payment_exceeds_balance", overpayment.ErrorCode);
        Assert.Contains("750000", overpayment.Message);

        // Paying the exact post-return balance of 750,000 VND succeeds and settles the sale
        var settled = await business.RecordPaymentAsync(tenantId, sale.Id, "pay-exact-1", new RecordBusinessPaymentRequest(750000, "Cash", null, null));
        Assert.True(settled.Success);
        Assert.Equal(750000m, settled.Data!.PaidAmount);
        Assert.Equal(0m, settled.Data.OutstandingBalance);
        Assert.Equal("Paid", settled.Data.PaymentStatus);
    }

    [Fact]
    public async Task GetDashboardAsync_DeductsReturnedCogsForRestockedPartialAndFullReturns()
    {
        var (db, business, _, tenantId, userId) = Setup("en");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Chị Hoa", "0903334445", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Tôm hùm", null, "kg", 500000, null, 300000, 20, 2, true))).Data!;

        // Sale of 4 kg @ 500,000 (unit cost 300,000) -> Sales = 2,000,000, COGS = 1,200,000, Profit = 800,000
        var sale = (await business.CreateSaleAsync(tenantId, "cogs-sale-1", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 4, 500000)],
            PaymentAmount: 0,
            PaymentMethod: "Cash"))).Data!;
        var lineId = sale.Items.Single().Id;

        // Partial restocked return of 1 kg -> Sales = 1,500,000, COGS = 900,000, Profit = 600,000
        var partialReturn = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "cogs-ret-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 1)],
            RestockInventory: true,
            Reason: "Partial return"));
        Assert.True(partialReturn.Success);

        var dashPartial = (await business.GetDashboardAsync(tenantId, "month")).Data!;
        Assert.Equal(1500000m, dashPartial.PeriodSales);
        Assert.Equal(900000m, dashPartial.PeriodCogs);
        Assert.Equal(600000m, dashPartial.PeriodNetProfit);

        // Return remaining 3 kg (full restocked return) -> Sales = 0, COGS = 0, Profit = 0
        var fullReturn = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "cogs-ret-2", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 3)],
            RestockInventory: true,
            Reason: "Full return"));
        Assert.True(fullReturn.Success);

        var dashFull = (await business.GetDashboardAsync(tenantId, "month")).Data!;
        Assert.Equal(0m, dashFull.PeriodSales);
        Assert.Equal(0m, dashFull.PeriodCogs);
        Assert.Equal(0m, dashFull.PeriodNetProfit);
    }

    [Theory]
    [InlineData("en", "returns")]
    [InlineData("vi", "trả hàng")]
    public async Task VoidAndCorrectSaleAsync_WithRecordedReturns_RejectWithConflictAndDoNotDoubleRestock(
        string acceptLanguage,
        string expectedLocalizedFragment)
    {
        var (db, business, _, tenantId, userId) = Setup(acceptLanguage);
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Tuấn", "0905556667", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Mực lá", null, "kg", 200000, null, 120000, 10, 2, true))).Data!;

        // Sell 5 kg -> stock becomes 5
        var sale = (await business.CreateSaleAsync(tenantId, "void-ret-sale-1", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 5, 200000)],
            PaymentAmount: 0,
            PaymentMethod: "Cash"))).Data!;
        var lineId = sale.Items.Single().Id;

        // Return 2 kg with RestockInventory = true -> stock becomes 7
        var ret = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "void-ret-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 2)],
            RestockInventory: true,
            Reason: "Partial return"));
        Assert.True(ret.Success);
        Assert.Equal(7m, (await business.GetProductAsync(tenantId, product.Id)).Data!.StockQuantity);

        // VoidSaleAsync must reject with 409 sale_has_returns and leave stock at 7
        var voidRes = await business.VoidSaleAsync(tenantId, sale.Id, userId, new VoidSaleRequest(false, "Attempt void"));
        Assert.False(voidRes.Success);
        Assert.Equal(409, voidRes.StatusCode);
        Assert.Equal("sale_has_returns", voidRes.ErrorCode);
        Assert.Contains(expectedLocalizedFragment, voidRes.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(7m, (await business.GetProductAsync(tenantId, product.Id)).Data!.StockQuantity);

        // CorrectSaleAsync must reject with 409 sale_has_returns and leave stock at 7
        var correctRes = await business.CorrectSaleAsync(tenantId, sale.Id, userId, "correct-ret-1", new CorrectSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 4, 200000)],
            Notes: "Attempt correction"));
        Assert.False(correctRes.Success);
        Assert.Equal(409, correctRes.StatusCode);
        Assert.Equal("sale_has_returns", correctRes.ErrorCode);
        Assert.Contains(expectedLocalizedFragment, correctRes.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(7m, (await business.GetProductAsync(tenantId, product.Id)).Data!.StockQuantity);
    }

    [Fact]
    public async Task UpdateSettingsAsync_CurrencySwitchVndToUsd_ConvertsDiscountsAndReturnsConsistently()
    {
        var (db, business, auth, tenantId, userId) = Setup("en", "VND");
        await using var _ = db;

        var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Chị Mai", "0907778889", null, null, null))).Data!;
        var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Cua biển", null, "kg", 250000, null, 150000, 10, 2, true))).Data!;

        // Sale: 4 kg @ 250,000 = 1,000,000 subtotal, 100,000 discount -> 900,000 VND total ($36)
        var sale = (await business.CreateSaleAsync(tenantId, "fx-sale-1", new CreateSaleRequest(
            customer.Id,
            [new CreateSaleItemRequest(product.Id, 4, 250000)],
            PaymentAmount: 0,
            PaymentMethod: "Cash",
            DiscountAmount: 100000))).Data!;
        var lineId = sale.Items.Single().Id;

        // Partial return: 1 kg @ 250,000 prorated for 10% discount -> 225,000 VND ($9)
        var ret = await business.CreateSaleReturnAsync(tenantId, sale.Id, userId, "fx-ret-1", new CreateSaleReturnRequest(
            [new CreateSaleReturnItemRequest(lineId, 1)],
            RestockInventory: true,
            Reason: "Damaged"));
        Assert.True(ret.Success);

        // Switch workspace currency from VND to USD (1 USD = 25,000 VND)
        var settingsRes = await auth.UpdateSettingsAsync(
            userId,
            tenantId,
            new UpdateSettingsRequest("Hải Sản Cô Ba", "USD", "retail"));
        Assert.True(settingsRes.Success);

        var convertedSale = (await business.GetSaleAsync(tenantId, sale.Id)).Data!;
        Assert.Equal("USD", convertedSale.Currency);
        Assert.Equal(36m, convertedSale.TotalAmount);
        Assert.Equal(4m, convertedSale.DiscountAmount);
        Assert.Equal(9m, convertedSale.ReturnedAmount);
        Assert.Equal(27m, convertedSale.OutstandingBalance);
        Assert.True(convertedSale.ReturnedAmount <= convertedSale.TotalAmount);

        var convertedReturn = Assert.Single(convertedSale.Returns!);
        Assert.Equal(9m, convertedReturn.TotalReturnAmount);
        var convertedReturnItem = Assert.Single(convertedReturn.Items);
        Assert.Equal(9m, convertedReturnItem.UnitPrice);
        Assert.Equal(9m, convertedReturnItem.LineTotal);
    }
}
