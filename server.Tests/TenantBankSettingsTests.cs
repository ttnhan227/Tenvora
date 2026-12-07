using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Models;
using Tenvora.Api.Repositories;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class TenantBankSettingsTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static AuthService CreateAuthService(AppDbContext db)
    {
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

        return new AuthService(
            db,
            new UserRepository(db),
            new TenantRepository(db),
            new RefreshTokenRepository(db),
            tokenService,
            new TestGoogleAuthValidator(),
            config,
            NullLogger<AuthService>.Instance
        );
    }

    private static async Task<(AuthService Service, Guid TenantId, Guid UserId)> SeedAdminAsync(AppDbContext db)
    {
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            CompanyName = "Hải Sản Cô Ba",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = "VND",
            BusinessType = "retail",
            OnboardingCompleted = true,
            Status = "Active"
        };
        var user = new User
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            Email = "coba@example.com",
            PasswordHash = "hash",
            Role = "TenantAdmin",
            PreferredCurrency = "VND",
            IsActive = true
        };
        db.Tenants.Add(tenant);
        db.Users.Add(user);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (CreateAuthService(db), tenant.Id, user.Id);
    }

    [Fact]
    public async Task UpdateSettings_SavesAndClearsBankAndReceiptFooterFields()
    {
        await using var db = Db();
        var (service, tenantId, userId) = await SeedAdminAsync(db);

        var saved = await service.UpdateSettingsAsync(
            userId,
            tenantId,
            new UpdateSettingsRequest(
                "Hải Sản Cô Ba",
                "VND",
                "retail",
                "Cô Ba",
                "0912345678",
                "vcb",
                "1023 4567 89",
                "NGUYEN THI BA",
                "Cảm ơn quý khách đã ủng hộ!"
            )
        );

        Assert.True(saved.Success);
        Assert.Equal("VCB", saved.Data!.BankBin);
        Assert.Equal("1023456789", saved.Data.BankAccountNumber);
        Assert.Equal("NGUYEN THI BA", saved.Data.BankAccountName);
        Assert.Equal("Cảm ơn quý khách đã ủng hộ!", saved.Data.ReceiptFooter);

        var profile = await service.GetProfileAsync(userId);
        Assert.True(profile.Success);
        Assert.Equal("VCB", profile.Data!.BankBin);
        Assert.Equal("1023456789", profile.Data.BankAccountNumber);

        // Sending empty strings clears optional bank/receipt settings
        var cleared = await service.UpdateSettingsAsync(
            userId,
            tenantId,
            new UpdateSettingsRequest(
                "Hải Sản Cô Ba",
                "VND",
                "retail",
                "Cô Ba",
                "0912345678",
                "",
                "",
                "",
                ""
            )
        );

        Assert.True(cleared.Success);
        Assert.Null(cleared.Data!.BankBin);
        Assert.Null(cleared.Data.BankAccountNumber);
        Assert.Null(cleared.Data.BankAccountName);
        Assert.Null(cleared.Data.ReceiptFooter);
    }

    [Theory]
    [InlineData("VCB/../../evil", "1023456789")]
    [InlineData("A", "1023456789")]
    [InlineData("VCB", "123")]
    [InlineData("VCB", "10234?amount=1")]
    public async Task UpdateSettings_RejectsMalformedBankBinOrAccountNumber(string bankBin, string accountNumber)
    {
        await using var db = Db();
        var (service, tenantId, userId) = await SeedAdminAsync(db);

        var result = await service.UpdateSettingsAsync(
            userId,
            tenantId,
            new UpdateSettingsRequest(
                "Hải Sản Cô Ba",
                "VND",
                "retail",
                null,
                null,
                bankBin,
                accountNumber
            )
        );

        Assert.False(result.Success);
    }
}
