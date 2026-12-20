using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Repositories;

namespace Tenvora.Api.Services;

public sealed class AuthService : IAuthService
{
    private readonly AppDbContext _context;
    private readonly IUserRepository _userRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly TokenService _tokenService;
    private readonly IGoogleAuthValidator _googleValidator;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthService> _logger;
    private readonly IAppLocalizer _localizer;

    public AuthService(
        AppDbContext context,
        IUserRepository userRepository,
        ITenantRepository tenantRepository,
        IRefreshTokenRepository refreshTokenRepository,
        TokenService tokenService,
        IGoogleAuthValidator googleValidator,
        IConfiguration configuration,
        ILogger<AuthService> logger,
        IAppLocalizer? localizer = null)
    {
        _context = context;
        _userRepository = userRepository;
        _tenantRepository = tenantRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _tokenService = tokenService;
        _googleValidator = googleValidator;
        _configuration = configuration;
        _logger = logger;
        _localizer = localizer ?? new AppLocalizer();
    }

    private string L(string key, params object[] args) => _localizer.GetString(key, args);

    public async Task<ApiResult<AuthResponse>> RegisterAsync(RegisterRequest request)
    {
        // Validate password strength
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 12)
            return ApiResult<AuthResponse>.Validation(L("error.password_too_short"), "password_too_short");
        if (!request.Password.Any(c => char.IsUpper(c)) || !request.Password.Any(c => char.IsLower(c)) || !request.Password.Any(c => char.IsDigit(c)))
            return ApiResult<AuthResponse>.Validation(L("error.password_complexity"), "password_complexity");

        var email = request.Email.Trim().ToLowerInvariant();
        var company = request.CompanyName.Trim();
        await using var write = await FinancialWriteScope.BeginAsync(_context, Guid.Empty);
        var emailAlreadyRegistered = await _context.Users.AnyAsync(u => u.Email.ToLower() == email);
        if (emailAlreadyRegistered)
        {
            return ApiResult<AuthResponse>.Conflict(L("error.duplicate_email"), "duplicate_email");
        }

        var companyExists = await _context.Tenants.AnyAsync(t => t.CompanyName == company);
        if (companyExists)
        {
            return ApiResult<AuthResponse>.Conflict(L("error.duplicate_company_name"), "duplicate_company_name");
        }

        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            CompanyName = request.CompanyName.Trim(),
            ApiKey = Guid.NewGuid().ToString("N"),
            PlanType = "Business",
            BaseCurrency = string.IsNullOrWhiteSpace(request.BaseCurrency) ? "USD" : request.BaseCurrency.Trim().ToUpperInvariant(),
            Status = "Active",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        var user = new User
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            Email = request.Email.Trim().ToLowerInvariant(),
            PasswordHash = PasswordHasher.Hash(request.Password),
            HasPassword = true,
            Role = "TenantAdmin",
            IsActive = true,
            PreferredCurrency = tenant.BaseCurrency,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await _tenantRepository.AddAsync(tenant);
        await _userRepository.AddAsync(user);

        var response = await BuildAuthResponseAsync(user, tenant.CompanyName);
        if (write != null) await write.CommitAsync();
        return response;
    }

    public async Task<ApiResult<AuthResponse>> LoginAsync(LoginRequest request)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user is not null && !user.HasPassword)
        {
            return ApiResult<AuthResponse>.Unauthorized(L("error.google_only_account"), "google_only_account");
        }

        if (user is null || !PasswordHasher.Verify(user.PasswordHash, request.Password))
        {
            return ApiResult<AuthResponse>.Unauthorized(L("error.invalid_credentials"), "invalid_credentials");
        }

        if (!user.IsActive)
        {
            return ApiResult<AuthResponse>.Forbidden(L("error.account_inactive"), "account_inactive");
        }

        return await BuildAuthResponseAsync(user, user.Tenant?.CompanyName ?? string.Empty);
    }

    public async Task<ApiResult<AuthResponse>> GoogleLoginAsync(GoogleLoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Credential))
        {
            return ApiResult<AuthResponse>.Validation(L("error.google_credential_required"), "google_credential_required");
        }

        var clientId = Environment.GetEnvironmentVariable("GOOGLE_CLIENT_ID")
            ?? _configuration["GoogleAuth:ClientId"]
            ?? _configuration["GOOGLE_CLIENT_ID"]
            ?? string.Empty;

        if (string.IsNullOrWhiteSpace(clientId))
        {
            return ApiResult<AuthResponse>.ServiceUnavailable(L("error.google_not_configured"), "google_not_configured");
        }

        GoogleAuthPayload claims;
        try
        {
            claims = await _googleValidator.ValidateAsync(request.Credential.Trim(), clientId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Google credential verification failed.");
            return ApiResult<AuthResponse>.Unauthorized(L("error.google_invalid_credential"), "google_invalid_credential");
        }

        if (string.IsNullOrWhiteSpace(claims.Subject) || string.IsNullOrWhiteSpace(claims.Email) || !claims.EmailVerified)
        {
            return ApiResult<AuthResponse>.Unauthorized(L("error.google_email_unverified"), "google_email_unverified");
        }

        var googleSub = claims.Subject;
        var email = claims.Email.Trim().ToLowerInvariant();

        await using var write = await FinancialWriteScope.BeginAsync(_context, Guid.Empty);

        var user = await _userRepository.GetByGoogleSubAsync(googleSub);
        if (user is null)
        {
            user = await _userRepository.GetByEmailAsync(email);
            if (user is not null)
            {
                var googleIsAuthoritative = email.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(claims.HostedDomain);
                if (!googleIsAuthoritative)
                {
                    return ApiResult<AuthResponse>.Conflict(L("error.google_link_requires_password"), "google_link_requires_password");
                }

                if (!string.IsNullOrEmpty(user.GoogleSub) && user.GoogleSub != googleSub)
                {
                    return ApiResult<AuthResponse>.Conflict(L("error.google_linked_other"), "google_linked_other");
                }

                user.GoogleSub = googleSub;
                await _userRepository.UpdateAsync(user);
            }
            else
            {
                var name = !string.IsNullOrWhiteSpace(claims.Name) ? claims.Name.Trim() : email.Split('@')[0];
                var companyName = $"{name}'s Business";

                if (await _context.Tenants.AnyAsync(t => t.CompanyName == companyName))
                {
                    companyName = $"{companyName} ({Guid.NewGuid().ToString("N")[..4]})";
                }

                var tenant = new Tenant
                {
                    Id = Guid.NewGuid(),
                    CompanyName = companyName,
                    ApiKey = Guid.NewGuid().ToString("N"),
                    PlanType = "Business",
                    BaseCurrency = "USD",
                    Status = "Active",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                user = new User
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenant.Id,
                    Tenant = tenant,
                    Email = email,
                    FullName = name,
                    GoogleSub = googleSub,
                    PasswordHash = PasswordHasher.Hash(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")),
                    HasPassword = false,
                    Role = "TenantAdmin",
                    IsActive = true,
                    PreferredCurrency = tenant.BaseCurrency,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                await _tenantRepository.AddAsync(tenant);
                await _userRepository.AddAsync(user);
            }
        }

        if (!user.Email.Equals(email, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResult<AuthResponse>.Conflict(L("error.google_identity_mismatch"), "google_identity_mismatch");
        }

        if (!user.IsActive)
        {
            return ApiResult<AuthResponse>.Forbidden(L("error.account_inactive"), "account_inactive");
        }

        var response = await BuildAuthResponseAsync(user, user.Tenant?.CompanyName ?? string.Empty);
        if (write != null) await write.CommitAsync();
        return response;
    }

    public async Task<ApiResult<AuthResponse>> RefreshTokenAsync(RefreshTokenRequest request)
    {
        await using var write = await FinancialWriteScope.BeginAsync(_context, Guid.Empty);
        var token = await _refreshTokenRepository.GetByTokenAsync(request.RefreshToken);
        if (token is null || token.Revoked || token.ExpiresAt <= DateTime.UtcNow || token.User is null || !token.User.IsActive)
        {
            return ApiResult<AuthResponse>.Unauthorized(L("error.refresh_token_invalid"), "refresh_token_invalid");
        }

        token.Revoked = true;
        var newRefreshToken = _tokenService.CreateRefreshToken(token.UserId);
        var rawRefreshToken = newRefreshToken.Token;
        newRefreshToken.Token = TokenService.HashRefreshToken(rawRefreshToken);
        await _refreshTokenRepository.AddAsync(newRefreshToken);

        var accessToken = _tokenService.CreateAccessToken(token.User);
        var response = new AuthResponse(
            accessToken,
            rawRefreshToken,
            token.User.Id,
            token.User.TenantId,
            token.User.Email,
            token.User.Role,
            token.User.Tenant?.CompanyName ?? string.Empty,
            token.User.PreferredCurrency,
            token.User.GoogleLinked,
            token.User.HasPassword,
            token.User.Tenant?.BusinessType,
            token.User.Tenant?.OnboardingCompleted ?? false,
            token.User.FullName,
            token.User.PhoneNumber,
            token.User.Tenant?.BankBin,
            token.User.Tenant?.BankAccountNumber,
            token.User.Tenant?.BankAccountName,
            token.User.Tenant?.ReceiptFooter
        );

        if (write != null) await write.CommitAsync();
        return ApiResult<AuthResponse>.Ok(response);
    }

    public async Task<ApiResult> LogoutAsync(Guid userId, string? refreshToken = null)
    {
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var token = await _refreshTokenRepository.GetByTokenAsync(refreshToken.Trim());
            if (token != null)
            {
                token.Revoked = true;
                await _context.SaveChangesAsync();
            }
        }
        else if (userId != Guid.Empty)
        {
            await _refreshTokenRepository.RevokeUserTokensAsync(userId);
        }

        return ApiResult.Ok();
    }

    public async Task<ApiResult<UserProfileResponse>> GetProfileAsync(Guid userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return ApiResult<UserProfileResponse>.NotFound(L("error.user_not_found"));
        }

        var profile = new UserProfileResponse(
            user.Id,
            user.TenantId,
            user.Email,
            user.Role,
            user.IsActive,
            user.PreferredCurrency,
            user.Tenant?.CompanyName ?? string.Empty,
            user.GoogleLinked,
            user.HasPassword,
            user.Tenant?.BusinessType,
            user.Tenant?.OnboardingCompleted ?? false,
            user.FullName,
            user.PhoneNumber,
            user.Tenant?.BankBin,
            user.Tenant?.BankAccountNumber,
            user.Tenant?.BankAccountName,
            user.Tenant?.ReceiptFooter,
            ResolveTenantTimeZoneId(user.Tenant)
        );

        return ApiResult<UserProfileResponse>.Ok(profile);
    }

    public async Task<ApiResult> SetPasswordAsync(Guid userId, SetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.NewPassword) || request.NewPassword.Length < 12)
        {
            return ApiResult.Validation(L("error.password_too_short"), "password_too_short");
        }
        if (!request.NewPassword.Any(char.IsUpper) || !request.NewPassword.Any(char.IsLower) || !request.NewPassword.Any(char.IsDigit))
        {
            return ApiResult.Validation(L("error.password_complexity"), "password_complexity");
        }

        await using var write = await FinancialWriteScope.BeginAsync(_context, Guid.Empty);
        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return ApiResult.NotFound(L("error.user_not_found"));
        }

        if (user.HasPassword)
        {
            if (string.IsNullOrWhiteSpace(request.CurrentPassword))
            {
                return ApiResult.Validation(L("error.current_password_required"), "current_password_required");
            }
            if (!PasswordHasher.Verify(user.PasswordHash, request.CurrentPassword))
            {
                return ApiResult.Validation(L("error.current_password_incorrect"), "current_password_incorrect");
            }
        }

        user.PasswordHash = PasswordHasher.Hash(request.NewPassword);
        user.HasPassword = true;
        user.UpdatedAt = DateTime.UtcNow;
        await _userRepository.UpdateAsync(user);
        if (write != null) await write.CommitAsync();

        return ApiResult.Ok("Password updated successfully.");
    }

    public async Task<ApiResult<UserProfileResponse>> CompleteOnboardingAsync(Guid userId, Guid tenantId, CompleteOnboardingRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.CompanyName))
        {
            return ApiResult<UserProfileResponse>.Validation(L("error.business_name_required"), "business_name_required");
        }
        if (string.IsNullOrWhiteSpace(request.PreferredCurrency) || request.PreferredCurrency.Trim().Length != 3)
        {
            return ApiResult<UserProfileResponse>.Validation(L("error.currency_code_invalid"), "currency_code_invalid");
        }
        if (string.IsNullOrWhiteSpace(request.BusinessType))
        {
            return ApiResult<UserProfileResponse>.Validation(L("error.business_type_required"), "business_type_required");
        }

        await using var write = await FinancialWriteScope.BeginAsync(_context, tenantId);

        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return ApiResult<UserProfileResponse>.NotFound(L("error.user_not_found"));
        }
        if (!user.Role.Equals("TenantAdmin", StringComparison.Ordinal))
        {
            return ApiResult<UserProfileResponse>.Forbidden(L("error.onboarding_admin_only"), "forbidden");
        }

        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        if (tenant is null)
        {
            return ApiResult<UserProfileResponse>.NotFound(L("error.tenant_not_found"));
        }
        if (tenant.OnboardingCompleted)
        {
            return ApiResult<UserProfileResponse>.Conflict(L("error.onboarding_already_complete"), "onboarding_already_complete");
        }

        var oldCurrency = tenant.BaseCurrency?.Trim().ToUpperInvariant() ?? "USD";
        var currency = request.PreferredCurrency.Trim().ToUpperInvariant();
        var currencyChanged = !oldCurrency.Equals(currency, StringComparison.OrdinalIgnoreCase);

        tenant.CompanyName = request.CompanyName.Trim();
        tenant.BaseCurrency = currency;
        tenant.BusinessType = request.BusinessType.Trim().ToLowerInvariant();
        tenant.OnboardingCompleted = true;
        tenant.UpdatedAt = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(request.FullName))
        {
            user.FullName = request.FullName.Trim();
        }
        if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            user.PhoneNumber = request.PhoneNumber.Trim();
        }

        user.PreferredCurrency = currency;
        user.UpdatedAt = DateTime.UtcNow;

        if (currencyChanged)
        {
            await ConvertTenantCurrencyRecordsAsync(tenant.Id, oldCurrency, currency);
        }

        await _tenantRepository.UpdateAsync(tenant);
        await _userRepository.UpdateAsync(user);
        if (write != null) await write.CommitAsync();

        var profile = new UserProfileResponse(
            user.Id,
            user.TenantId,
            user.Email,
            user.Role,
            user.IsActive,
            user.PreferredCurrency,
            tenant.CompanyName,
            user.GoogleLinked,
            user.HasPassword,
            tenant.BusinessType,
            tenant.OnboardingCompleted,
            user.FullName,
            user.PhoneNumber,
            tenant.BankBin,
            tenant.BankAccountNumber,
            tenant.BankAccountName,
            tenant.ReceiptFooter,
            ResolveTenantTimeZoneId(tenant)
        );

        return ApiResult<UserProfileResponse>.Ok(profile);
    }

    public async Task<ApiResult<UserProfileResponse>> UpdateSettingsAsync(Guid userId, Guid tenantId, UpdateSettingsRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.CompanyName))
        {
            return ApiResult<UserProfileResponse>.Validation(L("error.business_name_required"), "business_name_required");
        }
        if (string.IsNullOrWhiteSpace(request.PreferredCurrency) || request.PreferredCurrency.Trim().Length != 3)
        {
            return ApiResult<UserProfileResponse>.Validation(L("error.currency_code_invalid"), "currency_code_invalid");
        }
        if (string.IsNullOrWhiteSpace(request.BusinessType))
        {
            return ApiResult<UserProfileResponse>.Validation(L("error.business_type_required"), "business_type_required");
        }

        await using var write = await FinancialWriteScope.BeginAsync(_context, tenantId);

        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return ApiResult<UserProfileResponse>.NotFound(L("error.user_not_found"));
        }
        if (!user.Role.Equals("TenantAdmin", StringComparison.Ordinal))
        {
            return ApiResult<UserProfileResponse>.Forbidden(L("error.settings_admin_only"), "forbidden");
        }

        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        if (tenant is null)
        {
            return ApiResult<UserProfileResponse>.NotFound(L("error.tenant_not_found"));
        }

        var oldCurrency = tenant.BaseCurrency?.Trim().ToUpperInvariant() ?? "USD";
        var currency = request.PreferredCurrency.Trim().ToUpperInvariant();
        var currencyChanged = !oldCurrency.Equals(currency, StringComparison.OrdinalIgnoreCase);

        if (!TryNormalizeBankBin(request.BankBin, out var bankBin, out var bankBinError))
        {
            return ApiResult<UserProfileResponse>.Validation(bankBinError!, "bank_bin_invalid");
        }
        if (!TryNormalizeBankAccountNumber(request.BankAccountNumber, out var bankAccountNumber, out var bankAccountError))
        {
            return ApiResult<UserProfileResponse>.Validation(bankAccountError!, "bank_account_invalid");
        }
        var bankAccountName = request.BankAccountName != null
            ? (string.IsNullOrWhiteSpace(request.BankAccountName) ? null : request.BankAccountName.Trim())
            : null;
        if (bankAccountName != null && bankAccountName.Length > 120)
        {
            return ApiResult<UserProfileResponse>.Validation(L("error.bank_account_name_too_long"), "bank_account_name_too_long");
        }
        var receiptFooter = request.ReceiptFooter != null
            ? (string.IsNullOrWhiteSpace(request.ReceiptFooter) ? null : request.ReceiptFooter.Trim())
            : null;
        if (receiptFooter != null && receiptFooter.Length > 300)
        {
            return ApiResult<UserProfileResponse>.Validation(L("error.receipt_footer_too_long"), "receipt_footer_too_long");
        }
        string? normalizedTimeZone = null;
        if (request.TimeZoneId != null)
        {
            if (!string.IsNullOrWhiteSpace(request.TimeZoneId))
            {
                var candidateTz = request.TimeZoneId.Trim();
                if (candidateTz.Length > 64 || !TimeZoneInfo.TryFindSystemTimeZoneById(candidateTz, out _))
                {
                    return ApiResult<UserProfileResponse>.Validation("Choose a valid time zone identifier.", "timezone_invalid");
                }
                normalizedTimeZone = candidateTz;
            }
            tenant.TimeZoneId = normalizedTimeZone;
        }

        tenant.CompanyName = request.CompanyName.Trim();
        tenant.BusinessType = request.BusinessType.Trim().ToLowerInvariant();
        tenant.BaseCurrency = currency;
        if (request.BankBin != null) tenant.BankBin = bankBin;
        if (request.BankAccountNumber != null) tenant.BankAccountNumber = bankAccountNumber;
        if (request.BankAccountName != null) tenant.BankAccountName = bankAccountName;
        if (request.ReceiptFooter != null) tenant.ReceiptFooter = receiptFooter;
        tenant.UpdatedAt = DateTime.UtcNow;

        user.PreferredCurrency = currency;
        user.FullName = string.IsNullOrWhiteSpace(request.FullName) ? user.FullName : request.FullName.Trim();
        user.PhoneNumber = request.PhoneNumber != null ? (string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim()) : user.PhoneNumber;
        user.UpdatedAt = DateTime.UtcNow;

        if (currencyChanged)
        {
            await ConvertTenantCurrencyRecordsAsync(tenantId, oldCurrency, currency);
        }

        await _tenantRepository.UpdateAsync(tenant);
        await _userRepository.UpdateAsync(user);
        if (write != null) await write.CommitAsync();

        var profile = new UserProfileResponse(
            user.Id,
            user.TenantId,
            user.Email,
            user.Role,
            user.IsActive,
            user.PreferredCurrency,
            tenant.CompanyName,
            user.GoogleLinked,
            user.HasPassword,
            tenant.BusinessType,
            tenant.OnboardingCompleted,
            user.FullName,
            user.PhoneNumber,
            tenant.BankBin,
            tenant.BankAccountNumber,
            tenant.BankAccountName,
            tenant.ReceiptFooter,
            ResolveTenantTimeZoneId(tenant)
        );

        return ApiResult<UserProfileResponse>.Ok(profile);
    }

    private static string ResolveTenantTimeZoneId(Tenant? tenant)
    {
        if (!string.IsNullOrWhiteSpace(tenant?.TimeZoneId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(tenant.TimeZoneId.Trim(), out _))
        {
            return tenant.TimeZoneId.Trim();
        }
        return string.Equals(tenant?.BaseCurrency?.Trim(), "VND", StringComparison.OrdinalIgnoreCase)
            ? "Asia/Ho_Chi_Minh"
            : "UTC";
    }

    private static bool TryNormalizeBankBin(string? raw, out string? normalized, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            normalized = null;
            return true;
        }
        var cleaned = raw.Trim().ToUpperInvariant();
        if (cleaned.Length < 2 || cleaned.Length > 16 || !cleaned.All(char.IsAsciiLetterOrDigit))
        {
            normalized = null;
            error = "Bank code / BIN must be 2 to 16 letters or digits.";
            return false;
        }
        normalized = cleaned;
        return true;
    }

    private static bool TryNormalizeBankAccountNumber(string? raw, out string? normalized, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            normalized = null;
            return true;
        }
        var cleaned = new string(raw.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (cleaned.Length < 4 || cleaned.Length > 34 || !cleaned.All(char.IsAsciiLetterOrDigit))
        {
            normalized = null;
            error = "Bank account number must be 4 to 34 letters or digits.";
            return false;
        }
        normalized = cleaned;
        return true;
    }

    private async Task<ApiResult<AuthResponse>> BuildAuthResponseAsync(User user, string companyName)
    {
        var accessToken = _tokenService.CreateAccessToken(user);
        var refreshToken = _tokenService.CreateRefreshToken(user.Id);
        var rawRefreshToken = refreshToken.Token;
        refreshToken.Token = TokenService.HashRefreshToken(rawRefreshToken);
        await _refreshTokenRepository.AddAsync(refreshToken);

        var response = new AuthResponse(
            accessToken,
            rawRefreshToken,
            user.Id,
            user.TenantId,
            user.Email,
            user.Role,
            companyName,
            user.PreferredCurrency,
            user.GoogleLinked,
            user.HasPassword,
            user.Tenant?.BusinessType,
            user.Tenant?.OnboardingCompleted ?? false,
            user.FullName,
            user.PhoneNumber,
            user.Tenant?.BankBin,
            user.Tenant?.BankAccountNumber,
            user.Tenant?.BankAccountName,
            user.Tenant?.ReceiptFooter,
            ResolveTenantTimeZoneId(user.Tenant)
        );

        return ApiResult<AuthResponse>.Ok(response);
    }

    private async Task ConvertTenantCurrencyRecordsAsync(Guid tenantId, string oldCurrency, string newCurrency)
    {
        // 1. Convert all Products (DefaultPrice and CostPrice)
        var products = await _context.Products.Where(p => p.TenantId == tenantId).ToListAsync();
        foreach (var product in products)
        {
            var fromCur = string.IsNullOrWhiteSpace(product.Currency) ? oldCurrency : product.Currency;
            product.DefaultPrice = CurrencyConverter.Convert(product.DefaultPrice, fromCur, newCurrency);
            if (product.CostPrice > 0)
            {
                product.CostPrice = CurrencyConverter.Convert(product.CostPrice, fromCur, newCurrency);
            }
            product.Currency = newCurrency;
            product.UpdatedAt = DateTime.UtcNow;
        }

        // 2. Convert all Sales, SaleItems, Payments, and SaleReturns
        var sales = await _context.Sales
            .Include(s => s.Items)
            .Include(s => s.Payments)
            .Include(s => s.Returns)
                .ThenInclude(r => r.Items)
            .Where(s => s.TenantId == tenantId)
            .ToListAsync();
        foreach (var sale in sales)
        {
            var fromCur = string.IsNullOrWhiteSpace(sale.Currency) ? oldCurrency : sale.Currency;
            sale.TotalAmount = CurrencyConverter.Convert(sale.TotalAmount, fromCur, newCurrency);
            sale.DiscountAmount = CurrencyConverter.Convert(sale.DiscountAmount, fromCur, newCurrency);
            sale.ReturnedAmount = Math.Min(
                sale.TotalAmount,
                CurrencyConverter.Convert(sale.ReturnedAmount, fromCur, newCurrency));
            sale.Currency = newCurrency;
            sale.UpdatedAt = DateTime.UtcNow;

            foreach (var item in sale.Items)
            {
                item.UnitPrice = CurrencyConverter.Convert(item.UnitPrice, fromCur, newCurrency);
                if (item.UnitCost.HasValue)
                {
                    item.UnitCost = CurrencyConverter.Convert(item.UnitCost.Value, fromCur, newCurrency);
                }
                item.LineTotal = CurrencyConverter.Convert(item.LineTotal, fromCur, newCurrency);
            }
            foreach (var payment in sale.Payments)
            {
                payment.Amount = CurrencyConverter.Convert(payment.Amount, fromCur, newCurrency);
                payment.Currency = newCurrency;
            }
            foreach (var saleReturn in sale.Returns)
            {
                saleReturn.TotalReturnAmount = CurrencyConverter.Convert(saleReturn.TotalReturnAmount, fromCur, newCurrency);
                foreach (var returnItem in saleReturn.Items)
                {
                    returnItem.UnitPrice = CurrencyConverter.Convert(returnItem.UnitPrice, fromCur, newCurrency);
                    returnItem.LineTotal = CurrencyConverter.Convert(returnItem.LineTotal, fromCur, newCurrency);
                }
            }
        }

        // 3. Convert all Purchases, PurchaseItems, and PurchasePayments
        var purchases = await _context.Purchases
            .Include(p => p.Items)
            .Include(p => p.Payments)
            .Where(p => p.TenantId == tenantId)
            .ToListAsync();
        foreach (var purchase in purchases)
        {
            var fromCur = string.IsNullOrWhiteSpace(purchase.Currency) ? oldCurrency : purchase.Currency;
            purchase.TotalAmount = CurrencyConverter.Convert(purchase.TotalAmount, fromCur, newCurrency);
            purchase.Currency = newCurrency;
            purchase.UpdatedAt = DateTime.UtcNow;

            foreach (var item in purchase.Items)
            {
                item.UnitCost = CurrencyConverter.Convert(item.UnitCost, fromCur, newCurrency);
                item.LineTotal = CurrencyConverter.Convert(item.LineTotal, fromCur, newCurrency);
            }
            foreach (var payment in purchase.Payments)
            {
                payment.Amount = CurrencyConverter.Convert(payment.Amount, fromCur, newCurrency);
                payment.Currency = newCurrency;
            }
        }

        // 4. Convert all BusinessExpenses and RecurringExpenseTemplates
        var expenses = await _context.BusinessExpenses.Where(e => e.TenantId == tenantId).ToListAsync();
        foreach (var expense in expenses)
        {
            var fromCur = string.IsNullOrWhiteSpace(expense.Currency) ? oldCurrency : expense.Currency;
            expense.Amount = CurrencyConverter.Convert(expense.Amount, fromCur, newCurrency);
            expense.Currency = newCurrency;
        }

        var recurringTemplates = await _context.RecurringExpenseTemplates.Where(r => r.TenantId == tenantId).ToListAsync();
        foreach (var template in recurringTemplates)
        {
            var fromCur = string.IsNullOrWhiteSpace(template.Currency) ? oldCurrency : template.Currency;
            template.Amount = CurrencyConverter.Convert(template.Amount, fromCur, newCurrency);
            template.Currency = newCurrency;
            template.UpdatedAt = DateTime.UtcNow;
        }

        // 5. Update any other users in this tenant to match the new currency
        var tenantUsers = await _context.Users.Where(u => u.TenantId == tenantId).ToListAsync();
        foreach (var tenantUser in tenantUsers)
        {
            tenantUser.PreferredCurrency = newCurrency;
            tenantUser.UpdatedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();
    }
}
