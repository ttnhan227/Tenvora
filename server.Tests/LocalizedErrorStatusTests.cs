using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tenvora.Api.Common;
using Tenvora.Api.Controllers;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Repositories;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public class LocalizedErrorStatusTests
{
    private sealed class FixedCultureLocalizer(string cultureCode) : IAppLocalizer
    {
        private readonly AppLocalizer _inner = new();

        public string CurrentCultureCode => cultureCode;
        public string GetString(string key, params object[] args) => _inner.GetStringForCulture(cultureCode, key, args);
        public string GetStringForCulture(string code, string key, params object[] args) => _inner.GetStringForCulture(code, key, args);
        public string GetProposalSummary(string intent, params object[] args) => _inner.GetProposalSummaryForCulture(cultureCode, intent, args);
        public string GetProposalSummaryForCulture(string code, string intent, params object[] args) => _inner.GetProposalSummaryForCulture(code, intent, args);
        public string GetExecutionMessage(string intent, params object[] args) => _inner.GetExecutionMessageForCulture(cultureCode, intent, args);
        public string GetExecutionMessageForCulture(string code, string intent, params object[] args) => _inner.GetExecutionMessageForCulture(code, intent, args);
        public string GetClarification(string key, params object[] args) => _inner.GetStringForCulture(cultureCode, key.StartsWith("clarification.") ? key : $"clarification.{key}", args);
    }

    private sealed class StubGoogleAuthValidator : IGoogleAuthValidator
    {
        public Task<GoogleAuthPayload> ValidateAsync(string idToken, string expectedClientId) =>
            throw new InvalidOperationException("Not used in this test.");
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tenvora-i18n-{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options);
    }

    private static async Task<(BusinessService Service, Guid TenantId, Guid CustomerId, Guid ProductId)> SeedWorkspaceAsync(
        AppDbContext db, string cultureCode)
    {
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = $"Shop {tenantId:N}",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = "VND",
            Status = "Active"
        });
        await db.SaveChangesAsync();

        var service = new BusinessService(db, new FixedCultureLocalizer(cultureCode));
        var customer = (await service.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Chị Hoa", "0901234567", null, null, null))).Data!;
        var product = (await service.CreateProductAsync(
            tenantId,
            new CreateProductRequest(
                Name: "Gạo ST25",
                Sku: "GAO-25",
                Unit: "kg",
                DefaultPrice: 35000m,
                Notes: null,
                CostPrice: 25000m,
                StockQuantity: 5m,
                MinStockLevel: 2m,
                TrackInventory: true))).Data!;
        return (service, tenantId, customer.Id, product.Id);
    }

    private static AuthService CreateAuthService(AppDbContext db, string cultureCode)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "test-secret-key-that-is-at-least-32-characters-long-12345",
                ["Jwt:Issuer"] = "TenvoraTest",
                ["Jwt:Audience"] = "TenvoraTest"
            })
            .Build();

        return new AuthService(
            db,
            new UserRepository(db),
            new TenantRepository(db),
            new RefreshTokenRepository(db),
            new TokenService(Options.Create(new JwtSettings
            {
                Secret = "test-secret-key-that-is-at-least-32-characters-long-12345",
                Issuer = "TenvoraTest",
                Audience = "TenvoraTest"
            })),
            new StubGoogleAuthValidator(),
            config,
            NullLogger<AuthService>.Instance,
            new FixedCultureLocalizer(cultureCode));
    }

    [Theory]
    [InlineData("vi", "không đủ tồn kho")]
    [InlineData("en", "Insufficient stock")]
    public async Task CreateSale_InsufficientStock_ReturnsLocalized400WithErrorCode(string culture, string expectedSubstring)
    {
        await using var db = CreateDb();
        var (service, tenantId, customerId, productId) = await SeedWorkspaceAsync(db, culture);

        var result = await service.CreateSaleAsync(
            tenantId,
            $"stock-key-{culture}",
            new CreateSaleRequest(customerId, [new CreateSaleItemRequest(productId, 10m, 35000m)], 350000m, "Cash", null, null));

        Assert.False(result.Success);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("insufficient_stock", result.ErrorCode);
        Assert.Contains(expectedSubstring, result.Message, StringComparison.OrdinalIgnoreCase);

        var actionResult = Assert.IsType<BadRequestObjectResult>(result.ToActionResult());
        Assert.Equal(400, actionResult.StatusCode);
    }

    [Theory]
    [InlineData("vi", "không thể vượt quá")]
    [InlineData("en", "cannot exceed")]
    public async Task RecordPayment_ExceedsBalance_ReturnsLocalized400WithErrorCode(string culture, string expectedSubstring)
    {
        await using var db = CreateDb();
        var (service, tenantId, customerId, productId) = await SeedWorkspaceAsync(db, culture);

        var sale = (await service.CreateSaleAsync(
            tenantId,
            $"sale-credit-{culture}",
            new CreateSaleRequest(customerId, [new CreateSaleItemRequest(productId, 2m, 35000m)], 0m, "Cash", null, null))).Data!;

        var singleResult = await service.RecordPaymentAsync(
            tenantId,
            sale.Id,
            $"pay-over-{culture}",
            new RecordBusinessPaymentRequest(100000m, "Cash", null, null, null));

        Assert.False(singleResult.Success);
        Assert.Equal(400, singleResult.StatusCode);
        Assert.Equal("payment_exceeds_balance", singleResult.ErrorCode);
        Assert.Contains(expectedSubstring, singleResult.Message, StringComparison.OrdinalIgnoreCase);
        Assert.IsType<BadRequestObjectResult>(singleResult.ToActionResult());

        var accountResult = await service.RecordCustomerAccountPaymentAsync(
            tenantId,
            customerId,
            $"acct-over-{culture}",
            new RecordCustomerAccountPaymentRequest(100000m, "Cash", null, null, null));

        Assert.False(accountResult.Success);
        Assert.Equal(400, accountResult.StatusCode);
        Assert.Equal("payment_exceeds_balance", accountResult.ErrorCode);
        Assert.Contains(expectedSubstring, accountResult.Message, StringComparison.OrdinalIgnoreCase);
        Assert.IsType<BadRequestObjectResult>(accountResult.ToActionResult());
    }

    [Theory]
    [InlineData("vi", "Đơn khách lẻ cần thanh toán đủ ngay")]
    [InlineData("en", "Walk-in sales must be paid in full")]
    public async Task CreateSale_WalkInCreditRejected_ReturnsLocalized400(string culture, string expectedSubstring)
    {
        await using var db = CreateDb();
        var (service, tenantId, _, productId) = await SeedWorkspaceAsync(db, culture);

        var result = await service.CreateSaleAsync(
            tenantId,
            $"walkin-credit-{culture}",
            new CreateSaleRequest(null, [new CreateSaleItemRequest(productId, 1m, 35000m)], 10000m, "Cash", null, null, IsWalkIn: true));

        Assert.False(result.Success);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("walkin_paid_in_full", result.ErrorCode);
        Assert.Contains(expectedSubstring, result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.IsType<BadRequestObjectResult>(result.ToActionResult());
    }

    [Theory]
    [InlineData("vi", "Không tìm thấy")]
    [InlineData("en", "not found")]
    public async Task NotFoundErrors_Return404EvenWhenMessageIsVietnamese(string culture, string expectedSubstring)
    {
        await using var db = CreateDb();
        var (service, tenantId, _, _) = await SeedWorkspaceAsync(db, culture);

        var missingSale = await service.GetSaleAsync(tenantId, Guid.NewGuid());
        Assert.False(missingSale.Success);
        Assert.Equal(404, missingSale.StatusCode);
        Assert.Equal("not_found", missingSale.ErrorCode);
        Assert.Contains(expectedSubstring, missingSale.Message, StringComparison.OrdinalIgnoreCase);
        var saleAction = Assert.IsType<NotFoundObjectResult>(missingSale.ToActionResult());
        Assert.Equal(404, saleAction.StatusCode);

        var missingCustomerPayment = await service.RecordCustomerAccountPaymentAsync(
            tenantId,
            Guid.NewGuid(),
            $"missing-cust-{culture}",
            new RecordCustomerAccountPaymentRequest(10000m, "Cash", null, null, null));
        Assert.False(missingCustomerPayment.Success);
        Assert.Equal(404, missingCustomerPayment.StatusCode);
        Assert.Equal("not_found", missingCustomerPayment.ErrorCode);
        Assert.Contains(expectedSubstring, missingCustomerPayment.Message, StringComparison.OrdinalIgnoreCase);
        Assert.IsType<NotFoundObjectResult>(missingCustomerPayment.ToActionResult());
    }

    [Theory]
    [InlineData("vi", "trùng mã")]
    [InlineData("en", "idempotency key")]
    public async Task IdempotencyConflict_Returns409EvenWhenMessageIsVietnamese(string culture, string expectedSubstring)
    {
        await using var db = CreateDb();
        var (service, tenantId, customerId, productId) = await SeedWorkspaceAsync(db, culture);
        var sharedKey = $"dup-sale-{culture}";

        var first = await service.CreateSaleAsync(
            tenantId,
            sharedKey,
            new CreateSaleRequest(customerId, [new CreateSaleItemRequest(productId, 1m, 35000m)], 35000m, "Cash", null, null));
        Assert.True(first.Success);

        var conflict = await service.CreateSaleAsync(
            tenantId,
            sharedKey,
            new CreateSaleRequest(customerId, [new CreateSaleItemRequest(productId, 2m, 35000m)], 70000m, "Cash", null, null));

        Assert.False(conflict.Success);
        Assert.Equal(409, conflict.StatusCode);
        Assert.Equal("idempotency_conflict", conflict.ErrorCode);
        Assert.Contains(expectedSubstring, conflict.Message, StringComparison.OrdinalIgnoreCase);
        if (culture == "vi")
        {
            Assert.DoesNotContain("idempotency", conflict.Message, StringComparison.OrdinalIgnoreCase);
        }
        var actionResult = Assert.IsType<ConflictObjectResult>(conflict.ToActionResult());
        Assert.Equal(409, actionResult.StatusCode);
    }

    [Theory]
    [InlineData("vi", "Tên cửa hàng này đã được sử dụng")]
    [InlineData("en", "Company name already exists")]
    public async Task Register_DuplicateCompanyName_Returns409WithLocalizedMessage(string culture, string expectedSubstring)
    {
        await using var db = CreateDb();
        var authService = CreateAuthService(db, culture);
        var controller = new AuthController(authService);

        var first = await authService.RegisterAsync(new RegisterRequest("Tiệm Cô Ba", "owner1@tenvora.test", "StrongPass1234", "VND"));
        Assert.True(first.Success);

        var duplicateResult = await authService.RegisterAsync(new RegisterRequest("Tiệm Cô Ba", "owner2@tenvora.test", "StrongPass1234", "VND"));
        Assert.False(duplicateResult.Success);
        Assert.Equal(409, duplicateResult.StatusCode);
        Assert.Equal("duplicate_company_name", duplicateResult.ErrorCode);
        Assert.Contains(expectedSubstring, duplicateResult.Message, StringComparison.OrdinalIgnoreCase);

        var httpResult = await controller.Register(new RegisterRequest("Tiệm Cô Ba", "owner3@tenvora.test", "StrongPass1234", "VND"));
        var conflict = Assert.IsType<ConflictObjectResult>(httpResult);
        Assert.Equal(409, conflict.StatusCode);
    }

    [Fact]
    public async Task DefaultAppLocalizer_RespectsCurrentUICultureFromAcceptLanguage()
    {
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            await using var db = CreateDb();
            var tenantId = Guid.NewGuid();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                CompanyName = "Tiệm Bánh Xanh",
                ApiKey = Guid.NewGuid().ToString("N"),
                BaseCurrency = "VND",
                Status = "Active"
            });
            await db.SaveChangesAsync();

            var service = new BusinessService(db);

            CultureInfo.CurrentUICulture = new CultureInfo("vi");
            var viMissing = await service.GetCustomerAsync(tenantId, Guid.NewGuid());
            Assert.Equal("Không tìm thấy khách hàng.", viMissing.Message);
            Assert.IsType<NotFoundObjectResult>(viMissing.ToActionResult());

            CultureInfo.CurrentUICulture = new CultureInfo("en");
            var enMissing = await service.GetCustomerAsync(tenantId, Guid.NewGuid());
            Assert.Equal("Customer not found.", enMissing.Message);
            Assert.IsType<NotFoundObjectResult>(enMissing.ToActionResult());
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }
}
