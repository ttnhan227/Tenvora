using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;

namespace Tenvora.Api.Services;

public sealed partial class BusinessService(AppDbContext db, IAppLocalizer? localizer = null) : IBusinessService
{
    private readonly IAppLocalizer _localizer = localizer ?? new AppLocalizer();

    private string L(string key, params object[] args) => _localizer.GetString(key, args);
    private async Task<List<BusinessCustomerDto>> ProjectCustomersAsync(
        Guid tenantId, IQueryable<Customer> query, string currency)
    {
        var customers = await query.OrderBy(c => c.Name).ToListAsync();
        if (customers.Count == 0) return [];

        var customerIds = customers.Select(c => c.Id).ToList();
        var saleStats = await db.Sales.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SaleStatuses.Posted && customerIds.Contains(s.CustomerId))
            .GroupBy(s => s.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key,
                TotalSales = g.Sum(s => s.TotalAmount > s.ReturnedAmount ? s.TotalAmount - s.ReturnedAmount : 0m),
                SalesCount = g.Count()
            })
            .ToDictionaryAsync(x => x.CustomerId);

        var paymentStats = await db.BusinessPayments.AsNoTracking()
            .Where(p => p.TenantId == tenantId && !p.IsReversed && p.Sale != null && p.Sale.Status == SaleStatuses.Posted && customerIds.Contains(p.CustomerId))
            .GroupBy(p => p.CustomerId)
            .Select(g => new { CustomerId = g.Key, TotalPaid = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.CustomerId, x => x.TotalPaid);

        return customers.Select(c =>
        {
            var total = saleStats.TryGetValue(c.Id, out var s) ? Money(s.TotalSales) : 0m;
            var salesCount = s?.SalesCount ?? 0;
            var paid = paymentStats.TryGetValue(c.Id, out var p) ? Money(p) : 0m;
            var outstanding = Money(Math.Max(0m, total - paid));
            return new BusinessCustomerDto(
                c.Id, c.Name, c.Phone, c.Email, c.Address, c.Notes,
                c.Status, currency, total, paid, outstanding, salesCount, c.CreatedAt, c.IsWalkIn, c.UpdatedAt);
        }).ToList();
    }

    public async Task<ApiResult<List<BusinessCustomerDto>>> GetCustomersAsync(
        Guid tenantId, string? search, string? status, bool? hasBalance = null, string? sort = null)
    {
        var query = db.Customers.AsNoTracking().Where(c => c.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(c => c.Name.ToLower().Contains(term) ||
                (c.Phone != null && c.Phone.ToLower().Contains(term)) ||
                (c.Email != null && c.Email.ToLower().Contains(term)));
        }
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(c => c.Status == status);

        var currency = await Currency(tenantId);
        IEnumerable<BusinessCustomerDto> mapped = await ProjectCustomersAsync(tenantId, query, currency);
        if (hasBalance == true) mapped = mapped.Where(c => c.OutstandingBalance > 0);
        else if (hasBalance == false) mapped = mapped.Where(c => c.OutstandingBalance <= 0);
        if (string.Equals(sort, "balance_desc", StringComparison.OrdinalIgnoreCase))
            mapped = mapped.OrderByDescending(c => c.OutstandingBalance).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase);
        return ApiResult<List<BusinessCustomerDto>>.Ok(mapped.ToList());
    }

    public async Task<ApiResult<BusinessCustomerDetailDto>> GetCustomerAsync(Guid tenantId, Guid customerId)
    {
        var customer = await db.Customers.AsNoTracking()
            .Include(c => c.Sales).ThenInclude(s => s.Items)
            .Include(c => c.Sales).ThenInclude(s => s.Payments)
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == customerId);
        if (customer == null) return ApiResult<BusinessCustomerDetailDto>.NotFound(L("error.customer_not_found"));
        var currency = await Currency(tenantId);
        var sales = customer.Sales.OrderByDescending(s => s.SoldAt).Select(MapSale).ToList();
        var payments = sales.SelectMany(s => s.Payments).OrderByDescending(p => p.PaidAt).ToList();
        return ApiResult<BusinessCustomerDetailDto>.Ok(new(MapCustomer(customer, currency), sales, payments));
    }

    public async Task<ApiResult<BusinessCustomerDto>> CreateCustomerAsync(Guid tenantId, CreateBusinessCustomerRequest request)
    {
        var name = request.Name.Trim();
        if (name.Length == 0) return ApiResult<BusinessCustomerDto>.Validation(L("error.customer_name_required"), "customer_name_required");
        var customer = new Customer
        {
            Id = Guid.NewGuid(), TenantId = tenantId, Name = name, Phone = Clean(request.Phone),
            Email = Clean(request.Email)?.ToLowerInvariant(), Address = Clean(request.Address), Notes = Clean(request.Notes),
            Status = "Active", IsWalkIn = request.IsWalkIn, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return ApiResult<BusinessCustomerDto>.Ok(MapCustomer(customer, await Currency(tenantId)));
    }

    public async Task<ApiResult<BusinessCustomerDto>> UpdateCustomerAsync(Guid tenantId, Guid customerId, UpdateBusinessCustomerRequest request)
    {
        var customer = await db.Customers.Include(c => c.Sales).ThenInclude(s => s.Payments)
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == customerId);
        if (customer == null) return ApiResult<BusinessCustomerDto>.NotFound(L("error.customer_not_found"));
        if (IsStaleVersion(customer.UpdatedAt, request.ExpectedUpdatedAtUtc))
            return ApiResult<BusinessCustomerDto>.Conflict(L("error.concurrency_conflict"), "concurrency_conflict");
        var name = request.Name.Trim();
        if (name.Length == 0) return ApiResult<BusinessCustomerDto>.Validation(L("error.customer_name_required"), "customer_name_required");
        if (request.Status is not ("Active" or "Archived")) return ApiResult<BusinessCustomerDto>.Validation(L("error.status_invalid"), "status_invalid");
        customer.Name = name;
        customer.Phone = Clean(request.Phone);
        customer.Email = Clean(request.Email)?.ToLowerInvariant();
        customer.Address = Clean(request.Address);
        customer.Notes = Clean(request.Notes);
        customer.Status = request.Status;
        customer.UpdatedAt = NextUpdatedAt(customer.UpdatedAt);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApiResult<BusinessCustomerDto>.Conflict(L("error.concurrency_conflict"), "concurrency_conflict");
        }
        return ApiResult<BusinessCustomerDto>.Ok(MapCustomer(customer, await Currency(tenantId)));
    }

    public async Task<ApiResult<RecordDeletionResultDto>> DeleteCustomerAsync(Guid tenantId, Guid customerId)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == customerId);
        if (customer == null) return ApiResult<RecordDeletionResultDto>.NotFound(L("error.customer_not_found"));

        var hasHistory = await db.Sales.AnyAsync(s => s.TenantId == tenantId && s.CustomerId == customerId)
            || await db.BusinessPayments.AnyAsync(p => p.TenantId == tenantId && p.CustomerId == customerId);

        if (hasHistory)
        {
            customer.Status = "Archived";
            customer.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return ApiResult<RecordDeletionResultDto>.Ok(
                new(customer.Id, customer.Name, DeletedPermanently: false, Archived: true),
                "Customer archived because it is linked to financial history.");
        }

        db.Customers.Remove(customer);
        await db.SaveChangesAsync();
        return ApiResult<RecordDeletionResultDto>.Ok(
            new(customer.Id, customer.Name, DeletedPermanently: true, Archived: false),
            "Customer deleted permanently.");
    }

    private static IQueryable<Product> ApplyStockFilter(IQueryable<Product> query, string? stock)
    {
        if (string.Equals(stock, "out_of_stock", StringComparison.OrdinalIgnoreCase))
            return query.Where(p => p.TrackInventory && p.StockQuantity <= 0);
        if (string.Equals(stock, "low_stock", StringComparison.OrdinalIgnoreCase))
            return query.Where(p => p.TrackInventory && p.StockQuantity > 0 && p.StockQuantity <= (p.MinStockLevel ?? 5));
        return query;
    }

    private static IQueryable<Product> ApplyCategoryFilter(IQueryable<Product> query, string? category)
    {
        if (string.IsNullOrWhiteSpace(category)) return query;
        var cat = category.Trim().ToLower();
        return query.Where(p => p.Category != null && p.Category.ToLower() == cat);
    }

    private static bool MatchesPaymentStatus(string actualStatus, string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return true;
        var normalized = filter.Trim().ToLowerInvariant().Replace("_", " ").Replace("-", " ");
        var actual = actualStatus.Trim().ToLowerInvariant();
        if (normalized == "partial" || normalized == "partially paid")
            return actual == "partially paid";
        return actual == normalized;
    }

    public async Task<ApiResult<List<ProductDto>>> GetProductsAsync(Guid tenantId, string? search, bool? active, string? stock = null, string? category = null)
    {
        var query = db.Products.AsNoTracking().Where(p => p.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(term)
                || (p.Sku != null && p.Sku.ToLower().Contains(term))
                || (p.Category != null && p.Category.ToLower().Contains(term)));
        }
        if (active.HasValue) query = query.Where(p => p.IsActive == active.Value);
        query = ApplyStockFilter(query, stock);
        query = ApplyCategoryFilter(query, category);
        var products = await query.OrderBy(p => p.Name).ToListAsync();
        return ApiResult<List<ProductDto>>.Ok(products.Select(MapProduct).ToList());
    }

    public async Task<ApiResult<ProductDto>> GetProductAsync(Guid tenantId, Guid productId)
    {
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == productId);
        return product == null ? ApiResult<ProductDto>.NotFound(L("error.product_not_found")) : ApiResult<ProductDto>.Ok(MapProduct(product));
    }

    public async Task<ApiResult<ProductDto>> CreateProductAsync(Guid tenantId, CreateProductRequest request)
    {
        var currency = await Currency(tenantId);
        var validation = ValidateProduct(request.Name, request.Unit, request.DefaultPrice, currency);
        if (validation != null) return ApiResult<ProductDto>.Validation(validation);
        if (request.CostPrice < 0 || !HasValidMonetaryScale(request.CostPrice, currency))
            return ApiResult<ProductDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.product_cost_vnd_invalid" : "error.product_cost_invalid"),
                "cost_price_invalid");
        if (request.StockQuantity < 0 || Scale(request.StockQuantity) > 4) return ApiResult<ProductDto>.Validation(L("error.product_stock_negative"), "stock_negative");
        if (request.MinStockLevel.HasValue && (request.MinStockLevel.Value < 0 || Scale(request.MinStockLevel.Value) > 4)) return ApiResult<ProductDto>.Validation(L("error.product_min_stock_negative"), "min_stock_negative");
        var image = NormalizeImageUrl(request.ImageDataUrl, tenantId, out var imageError);
        if (imageError != null) return ApiResult<ProductDto>.Validation(imageError, "image_invalid");
        var sku = Clean(request.Sku);
        if (sku != null && await db.Products.AnyAsync(p => p.TenantId == tenantId && p.Sku == sku))
            return ApiResult<ProductDto>.Conflict(L("error.duplicate_sku"), "duplicate_sku");
        var trackInventory = request.TrackInventory || request.StockQuantity > 0 || request.MinStockLevel.HasValue;
        var product = new Product
        {
            Id = Guid.NewGuid(), TenantId = tenantId, Name = request.Name.Trim(), Sku = sku, Category = Clean(request.Category), Unit = request.Unit.Trim(),
            DefaultPrice = RoundMoney(request.DefaultPrice, currency), CostPrice = RoundMoney(request.CostPrice, currency),
            StockQuantity = Money(request.StockQuantity), MinStockLevel = request.MinStockLevel.HasValue ? Money(request.MinStockLevel.Value) : null,
            Currency = currency, Notes = Clean(request.Notes), ImageDataUrl = image,
            IsActive = true, TrackInventory = trackInventory,
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return ApiResult<ProductDto>.Ok(MapProduct(product));
    }

    public async Task<ApiResult<ProductDto>> UpdateProductAsync(Guid tenantId, Guid productId, UpdateProductRequest request)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == productId);
        if (product == null) return ApiResult<ProductDto>.NotFound(L("error.product_not_found"));
        if (IsStaleVersion(product.UpdatedAt, request.ExpectedUpdatedAtUtc))
            return ApiResult<ProductDto>.Conflict(L("error.concurrency_conflict"), "concurrency_conflict");
        var validation = ValidateProduct(request.Name, request.Unit, request.DefaultPrice, product.Currency);
        if (validation != null) return ApiResult<ProductDto>.Validation(validation);
        if (request.CostPrice.HasValue && (request.CostPrice.Value < 0 || !HasValidMonetaryScale(request.CostPrice.Value, product.Currency)))
            return ApiResult<ProductDto>.Validation(
                L(IsZeroDecimalCurrency(product.Currency) ? "error.product_cost_vnd_invalid" : "error.product_cost_invalid"),
                "cost_price_invalid");
        if (request.MinStockLevel.HasValue && (request.MinStockLevel.Value < 0 || Scale(request.MinStockLevel.Value) > 4)) return ApiResult<ProductDto>.Validation(L("error.product_min_stock_negative"), "min_stock_negative");
        var image = NormalizeImageUrl(request.ImageDataUrl, tenantId, out var imageError);
        if (imageError != null) return ApiResult<ProductDto>.Validation(imageError, "image_invalid");
        var sku = Clean(request.Sku);
        if (sku != null && await db.Products.AnyAsync(p => p.TenantId == tenantId && p.Id != productId && p.Sku == sku))
            return ApiResult<ProductDto>.Conflict(L("error.duplicate_sku"), "duplicate_sku");
        product.Name = request.Name.Trim();
        product.Sku = sku;
        product.Category = Clean(request.Category);
        product.Unit = request.Unit.Trim();
        product.DefaultPrice = RoundMoney(request.DefaultPrice, product.Currency);
        if (request.CostPrice.HasValue) product.CostPrice = RoundMoney(request.CostPrice.Value, product.Currency);
        // Direct stock mutation is prohibited; all adjustments are recorded via CreateStockAdjustmentAsync.
        product.MinStockLevel = request.MinStockLevel.HasValue ? Money(request.MinStockLevel.Value) : null;
        product.IsActive = request.IsActive;
        if (request.TrackInventory.HasValue) product.TrackInventory = request.TrackInventory.Value;
        product.Notes = Clean(request.Notes);
        if (request.RemoveImage) product.ImageDataUrl = null;
        else if (image != null) product.ImageDataUrl = image;
        product.UpdatedAt = NextUpdatedAt(product.UpdatedAt);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApiResult<ProductDto>.Conflict(L("error.concurrency_conflict"), "concurrency_conflict");
        }
        return ApiResult<ProductDto>.Ok(MapProduct(product));
    }

    public async Task<ApiResult<RecordDeletionResultDto>> DeleteProductAsync(Guid tenantId, Guid productId)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == productId);
        if (product == null) return ApiResult<RecordDeletionResultDto>.NotFound(L("error.product_not_found"));

        var hasHistory = await db.SaleItems.AnyAsync(i => i.TenantId == tenantId && i.ProductId == productId)
            || await db.PurchaseItems.AnyAsync(i => i.TenantId == tenantId && i.ProductId == productId)
            || await db.StockAdjustments.AnyAsync(a => a.TenantId == tenantId && a.ProductId == productId);

        if (hasHistory)
        {
            product.IsActive = false;
            product.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return ApiResult<RecordDeletionResultDto>.Ok(
                new(product.Id, product.Name, DeletedPermanently: false, Archived: true),
                "Product archived because it is linked to financial or inventory history.");
        }

        db.Products.Remove(product);
        await db.SaveChangesAsync();
        return ApiResult<RecordDeletionResultDto>.Ok(
            new(product.Id, product.Name, DeletedPermanently: true, Archived: false),
            "Product deleted permanently.");
    }

    public async Task<ApiResult<List<SaleSummaryDto>>> GetSalesAsync(Guid tenantId, string? search, Guid? customerId, DateTime? from, DateTime? to, string? status = null, string? paymentStatus = null)
    {
        var query = db.Sales.AsNoTracking().Where(s => s.TenantId == tenantId)
            .Include(s => s.Customer).Include(s => s.Items).Include(s => s.Payments).Include(s => s.Returns).AsQueryable();
        if (customerId.HasValue) query = query.Where(s => s.CustomerId == customerId.Value);
        if (from.HasValue) query = query.Where(s => s.SoldAt >= Utc(from.Value.Date));
        if (to.HasValue) query = query.Where(s => s.SoldAt < Utc(to.Value.Date.AddDays(1)));
        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = status.Trim().ToLower();
            query = query.Where(s => s.Status.ToLower() == normalizedStatus);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(s => s.SaleNumber.ToLower().Contains(term) ||
                (s.Customer != null && s.Customer.Name.ToLower().Contains(term)) ||
                s.Items.Any(i => i.ProductName.ToLower().Contains(term)));
        }
        var sales = await query.OrderByDescending(s => s.SoldAt).ThenByDescending(s => s.CreatedAt).ToListAsync();
        var mapped = sales.Select(MapSale);
        if (!string.IsNullOrWhiteSpace(paymentStatus))
            mapped = mapped.Where(s => MatchesPaymentStatus(s.PaymentStatus, paymentStatus));
        return ApiResult<List<SaleSummaryDto>>.Ok(mapped.ToList());
    }

    public async Task<ApiResult<SaleSummaryDto>> GetSaleAsync(Guid tenantId, Guid saleId)
    {
        var sale = await FindSale(tenantId, saleId, true);
        return sale == null ? ApiResult<SaleSummaryDto>.NotFound(L("error.sale_not_found")) : ApiResult<SaleSummaryDto>.Ok(MapSale(sale));
    }

    public async Task<ApiResult<SaleSummaryDto>> CreateSaleAsync(Guid tenantId, string idempotencyKey, CreateSaleRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<SaleSummaryDto>.Validation(keyError, "idempotency_key_invalid");
        if (request.Items == null || request.Items.Count == 0) return ApiResult<SaleSummaryDto>.Validation(L("error.sale_items_required"), "sale_items_required");
        if (request.Items.Select(i => i.ProductId).Distinct().Count() != request.Items.Count)
            return ApiResult<SaleSummaryDto>.Validation(L("error.sale_duplicate_product"), "sale_duplicate_product");

        var requestHash = Hash(request);
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var existing = await db.Sales.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId && s.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash) return ApiResult<SaleSummaryDto>.Conflict(L("error.idempotency_conflict_sale"), "idempotency_conflict");
            var replay = await FindSale(tenantId, existing.Id, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<SaleSummaryDto>.Ok(MapSale(replay!));
        }

        var currency = await Currency(tenantId);
        Customer? customer;
        if (request.IsWalkIn)
        {
            customer = await db.Customers.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsWalkIn && c.Status == "Active");
            if (customer == null)
            {
                customer = new Customer
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    Name = IsZeroDecimalCurrency(currency) ? "Khách lẻ" : "Walk-in Customer",
                    Status = "Active",
                    IsWalkIn = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                db.Customers.Add(customer);
            }
        }
        else if (request.CustomerId.HasValue)
        {
            customer = await db.Customers.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == request.CustomerId.Value && c.Status == "Active");
        }
        else
        {
            customer = null;
        }
        if (customer == null) return ApiResult<SaleSummaryDto>.Validation(L("error.sale_customer_required"), "sale_customer_required");
        var productIds = request.Items.Select(i => i.ProductId).ToList();
        var products = await db.Products.Where(p => p.TenantId == tenantId && productIds.Contains(p.Id) && p.IsActive).ToListAsync();
        if (products.Count != productIds.Count) return ApiResult<SaleSummaryDto>.Validation(L("error.sale_products_unavailable"), "sale_products_unavailable");
        if (products.Any(p => p.Currency != currency)) return ApiResult<SaleSummaryDto>.Validation(L("error.sale_currency_mismatch"), "sale_currency_mismatch");

        var soldAt = Utc(request.SoldAt ?? DateTime.UtcNow);
        var dayStart = soldAt.Date;
        var next = await db.Sales.CountAsync(s => s.TenantId == tenantId && s.SoldAt >= dayStart && s.SoldAt < dayStart.AddDays(1)) + 1;
        var sale = new Sale
        {
            Id = Guid.NewGuid(), TenantId = tenantId, CustomerId = customer.Id,
            SaleNumber = $"SALE-{soldAt:yyyyMMdd}-{next:D4}", Currency = currency, Status = SaleStatuses.Posted,
            Notes = Clean(request.Notes), IdempotencyKey = idempotencyKey, RequestHash = requestHash,
            DueDate = request.DueDate.HasValue ? Utc(request.DueDate.Value) : null,
            SoldAt = soldAt, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, Customer = customer
        };
        foreach (var requested in request.Items)
        {
            if (requested.Quantity <= 0 || Scale(requested.Quantity) > 4)
                return ApiResult<SaleSummaryDto>.Validation(L("error.quantity_scale_invalid"), "quantity_invalid");
            var product = products.Single(p => p.Id == requested.ProductId);
            if (product.TrackInventory && product.StockQuantity < requested.Quantity)
                return ApiResult<SaleSummaryDto>.Validation(
                    L("error.insufficient_stock", product.Name, $"{product.StockQuantity:0.####}", $"{requested.Quantity:0.####}"),
                    "insufficient_stock");
        }
        foreach (var requested in request.Items)
        {
            var product = products.Single(p => p.Id == requested.ProductId);
            if (product.TrackInventory)
            {
                product.StockQuantity = Money(product.StockQuantity - requested.Quantity);
                product.UpdatedAt = DateTime.UtcNow;
            }
            var unitPrice = requested.UnitPrice ?? product.DefaultPrice;
            if (unitPrice < 0 || !HasValidMonetaryScale(unitPrice, currency))
                return ApiResult<SaleSummaryDto>.Validation(
                    L(IsZeroDecimalCurrency(currency) ? "error.unit_price_vnd_invalid" : "error.unit_price_invalid"),
                    "unit_price_invalid");
            var roundedUnitPrice = RoundMoney(unitPrice, currency);
            var total = RoundMoney(requested.Quantity * roundedUnitPrice, currency);
            sale.Items.Add(new SaleItem
            {
                Id = Guid.NewGuid(), TenantId = tenantId, SaleId = sale.Id, ProductId = product.Id,
                ProductName = product.Name, Unit = product.Unit, Quantity = requested.Quantity,
                UnitPrice = roundedUnitPrice, UnitCost = RoundMoney(product.CostPrice, currency), LineTotal = total, Product = product
            });
        }
        var subtotal = RoundMoney(sale.Items.Sum(i => i.LineTotal), currency);
        if (request.DiscountAmount < 0 || request.DiscountAmount >= subtotal || !HasValidMonetaryScale(request.DiscountAmount, currency))
            return ApiResult<SaleSummaryDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.sale_discount_vnd_invalid" : "error.sale_discount_invalid"),
                "sale_discount_invalid");
        sale.DiscountAmount = RoundMoney(request.DiscountAmount, currency);
        sale.TotalAmount = RoundMoney(subtotal - sale.DiscountAmount, currency);
        if (sale.TotalAmount <= 0) return ApiResult<SaleSummaryDto>.Validation(L("error.sale_total_positive"), "sale_total_positive");
        if (request.PaymentAmount < 0 || request.PaymentAmount > sale.TotalAmount || !HasValidMonetaryScale(request.PaymentAmount, currency))
            return ApiResult<SaleSummaryDto>.Validation(
                L(IsZeroDecimalCurrency(currency) ? "error.sale_initial_payment_vnd_invalid" : "error.sale_initial_payment_invalid"),
                "payment_amount_invalid");
        var initialPayment = RoundMoney(request.PaymentAmount, currency);
        if (customer.IsWalkIn && initialPayment < sale.TotalAmount)
            return ApiResult<SaleSummaryDto>.Validation(L("error.walkin_paid_in_full"), "walkin_paid_in_full");
        if (initialPayment > 0)
        {
            sale.Payments.Add(new Payment
            {
                Id = Guid.NewGuid(), TenantId = tenantId, SaleId = sale.Id, CustomerId = customer.Id,
                Amount = initialPayment, Currency = currency, Method = NormalizeMethod(request.PaymentMethod),
                IdempotencyKey = $"{sale.Id:N}:initial", RequestHash = requestHash,
                PaidAt = soldAt, CreatedAt = DateTime.UtcNow, Customer = customer
            });
        }
        db.Sales.Add(sale);
        await WebhookOutboxService.EnqueueAsync(
            db,
            tenantId,
            WebhookEventTypes.SaleRecorded,
            sale.Id.ToString("N"),
            new
            {
                saleId = sale.Id,
                saleNumber = sale.SaleNumber,
                customerId = sale.CustomerId,
                totalAmount = sale.TotalAmount,
                currency = sale.Currency,
                paidAmount = Money(sale.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount)),
                itemCount = sale.Items.Count,
                soldAt = sale.SoldAt
            });
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<SaleSummaryDto>.Ok(MapSale(sale));
    }

    public Task<ApiResult<CustomerAccountPaymentResultDto>> RecordCustomerAccountPaymentAsync(
        Guid tenantId, Guid customerId, string idempotencyKey, RecordCustomerAccountPaymentRequest request)
    {
        var requestHash = Hash(new { customerId, request.Amount, request.Method, request.Reference, request.Notes, request.PaidAt });
        return AccountPaymentAllocator.AllocateCustomerPaymentAsync(
            db, tenantId, customerId, idempotencyKey, requestHash, request, MapSale, _localizer);
    }

    public async Task<ApiResult<SaleSummaryDto>> RecordPaymentAsync(Guid tenantId, Guid saleId, string idempotencyKey, RecordBusinessPaymentRequest request)
    {
        var keyError = ValidateKey(idempotencyKey);
        if (keyError != null) return ApiResult<SaleSummaryDto>.Validation(keyError, "idempotency_key_invalid");
        var requestHash = Hash(new { saleId, request.Amount, request.Method, request.Reference, request.Notes, request.PaidAt });
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var existing = await db.BusinessPayments.AsNoTracking().FirstOrDefaultAsync(p => p.TenantId == tenantId && p.IdempotencyKey == idempotencyKey);
        if (existing != null)
        {
            if (existing.RequestHash != requestHash) return ApiResult<SaleSummaryDto>.Conflict(L("error.idempotency_conflict_payment"), "idempotency_conflict");
            var replay = await FindSale(tenantId, existing.SaleId, true);
            if (write != null) await write.CommitAsync();
            return ApiResult<SaleSummaryDto>.Ok(MapSale(replay!));
        }
        var sale = await FindSale(tenantId, saleId, false);
        if (sale == null) return ApiResult<SaleSummaryDto>.NotFound(L("error.sale_not_found"));
        if (sale.Status != SaleStatuses.Posted) return ApiResult<SaleSummaryDto>.Conflict(L("error.sale_cannot_receive_payments"), "state_conflict");
        var paid = RoundMoney(sale.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount), sale.Currency);
        var remaining = RoundMoney(Math.Max(0m, sale.TotalAmount - sale.ReturnedAmount - paid), sale.Currency);
        if (request.Amount <= 0 || !HasValidMonetaryScale(request.Amount, sale.Currency))
            return ApiResult<SaleSummaryDto>.Validation(
                L(IsZeroDecimalCurrency(sale.Currency) ? "error.payment_amount_vnd_invalid" : "error.payment_amount_invalid"),
                "payment_amount_invalid");
        if (request.Amount > remaining)
            return ApiResult<SaleSummaryDto>.Validation(
                L("error.payment_exceeds_sale_balance", $"{remaining:0.####}"),
                "payment_exceeds_balance");
        var payment = new Payment
        {
            Id = Guid.NewGuid(), TenantId = tenantId, SaleId = sale.Id, CustomerId = sale.CustomerId,
            Amount = RoundMoney(request.Amount, sale.Currency), Currency = sale.Currency, Method = NormalizeMethod(request.Method),
            Reference = Clean(request.Reference), Notes = Clean(request.Notes), IdempotencyKey = idempotencyKey,
            RequestHash = requestHash, PaidAt = Utc(request.PaidAt ?? DateTime.UtcNow), CreatedAt = DateTime.UtcNow,
            Customer = sale.Customer
        };
        sale.Payments.Add(payment);
        db.BusinessPayments.Add(payment);
        sale.UpdatedAt = DateTime.UtcNow;
        await WebhookOutboxService.EnqueueAsync(
            db,
            tenantId,
            WebhookEventTypes.PaymentReceived,
            payment.Id.ToString("N"),
            new
            {
                paymentId = payment.Id,
                saleId = payment.SaleId,
                customerId = payment.CustomerId,
                amount = payment.Amount,
                currency = payment.Currency,
                method = payment.Method,
                paidAt = payment.PaidAt
            });
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<SaleSummaryDto>.Ok(MapSale(sale));
    }

    public async Task<ApiResult<SaleSummaryDto>> ReverseSalePaymentAsync(
        Guid tenantId, Guid saleId, Guid paymentId, Guid? userId, ReversePaymentRequest request)
    {
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var sale = await FindSale(tenantId, saleId, false);
        if (sale == null) return ApiResult<SaleSummaryDto>.NotFound(L("error.sale_not_found"));
        var payment = sale.Payments.FirstOrDefault(p => p.Id == paymentId);
        if (payment == null) return ApiResult<SaleSummaryDto>.NotFound(L("error.payment_not_found_on_sale"));
        if (payment.IsReversed) return ApiResult<SaleSummaryDto>.Conflict(L("error.payment_already_reversed"), "state_conflict");

        payment.IsReversed = true;
        payment.ReversedAt = DateTime.UtcNow;
        payment.ReversedByUserId = userId;
        payment.ReversalReason = Clean(request.Reason) ?? "Payment reversed by user";
        sale.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<SaleSummaryDto>.Ok(MapSale(sale));
    }

    public async Task<ApiResult<SaleSummaryDto>> VoidSaleAsync(
        Guid tenantId, Guid saleId, Guid? userId = null, VoidSaleRequest? request = null)
    {
        await using var write = await FinancialWriteScope.BeginAsync(db, tenantId);
        var sale = await FindSale(tenantId, saleId, false);
        if (sale == null) return ApiResult<SaleSummaryDto>.NotFound(L("error.sale_not_found"));
        if (sale.Status == SaleStatuses.Voided) return ApiResult<SaleSummaryDto>.Ok(MapSale(sale));
        if (sale.ReturnedAmount > 0m || sale.Returns.Count > 0 || await db.SaleReturns.AnyAsync(r => r.TenantId == tenantId && r.SaleId == sale.Id))
            return ApiResult<SaleSummaryDto>.Conflict(L("error.sale_has_returns"), "sale_has_returns");

        var activePayments = sale.Payments.Where(p => !p.IsReversed).ToList();
        if (activePayments.Count > 0)
        {
            if (request == null || !request.ReversePayments)
                return ApiResult<SaleSummaryDto>.Conflict(L("error.sale_void_active_payments"), "sale_has_active_payments");

            foreach (var payment in activePayments)
            {
                payment.IsReversed = true;
                payment.ReversedAt = DateTime.UtcNow;
                payment.ReversedByUserId = userId;
                payment.ReversalReason = Clean(request.Reason) ?? $"Reversed due to voiding sale {sale.SaleNumber}";
            }
        }

        var productIds = sale.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => p.TenantId == tenantId && productIds.Contains(p.Id)).ToListAsync();
        foreach (var item in sale.Items)
        {
            var product = products.FirstOrDefault(p => p.Id == item.ProductId);
            if (product != null && product.TrackInventory)
            {
                product.StockQuantity = Money(product.StockQuantity + item.Quantity);
                product.UpdatedAt = DateTime.UtcNow;
            }
        }

        sale.Status = SaleStatuses.Voided;
        sale.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
        return ApiResult<SaleSummaryDto>.Ok(MapSale(sale));
    }

    public async Task<ApiResult<CustomerStatementDto>> GetCustomerStatementAsync(
        Guid tenantId, Guid customerId, DateTime? from, DateTime? to)
    {
        var customer = await db.Customers.AsNoTracking()
            .Include(c => c.Sales).ThenInclude(s => s.Payments)
            .Include(c => c.Sales).ThenInclude(s => s.Returns)
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == customerId);
        if (customer == null) return ApiResult<CustomerStatementDto>.NotFound(L("error.customer_not_found"));

        var currency = await Currency(tenantId);
        var customerDto = MapCustomer(customer, currency);

        var fromUtc = from.HasValue ? Utc(from.Value.Date) : (DateTime?)null;
        var toUtc = to.HasValue ? Utc(to.Value.Date.AddDays(1)) : (DateTime?)null;

        var allEvents = new List<(DateTime Date, string Type, string Reference, decimal Debit, decimal Credit, string? Notes, bool IsReversed)>();

        foreach (var sale in customer.Sales.Where(s => s.Status == SaleStatuses.Posted))
        {
            allEvents.Add((sale.SoldAt, "Sale", sale.SaleNumber, sale.TotalAmount, 0m, sale.Notes, false));
            foreach (var payment in sale.Payments)
            {
                allEvents.Add((payment.PaidAt, "Payment", $"{sale.SaleNumber} ({payment.Method})", 0m, payment.Amount, payment.Notes, payment.IsReversed));
                if (payment.IsReversed)
                {
                    allEvents.Add((payment.ReversedAt ?? payment.PaidAt, "Payment reversal", $"{sale.SaleNumber} (Reversal)", payment.Amount, 0m, payment.ReversalReason ?? "Payment reversed", true));
                }
            }
            foreach (var ret in sale.Returns)
            {
                allEvents.Add((ret.ReturnDate, "Return", ret.ReturnNumber, 0m, ret.TotalReturnAmount, ret.Reason, false));
            }
        }

        var sorted = allEvents.OrderBy(e => e.Date).ToList();

        decimal openingBalance = 0m;
        var periodEntries = new List<CustomerStatementEntryDto>();
        decimal currentBalance = 0m;
        decimal totalDebits = 0m;
        decimal totalCredits = 0m;

        foreach (var ev in sorted)
        {
            if (fromUtc.HasValue && ev.Date < fromUtc.Value)
            {
                openingBalance = Money(openingBalance + ev.Debit - ev.Credit);
                currentBalance = openingBalance;
            }
            else if (!toUtc.HasValue || ev.Date < toUtc.Value)
            {
                currentBalance = Money(currentBalance + ev.Debit - ev.Credit);
                totalDebits = Money(totalDebits + ev.Debit);
                totalCredits = Money(totalCredits + ev.Credit);
                periodEntries.Add(new CustomerStatementEntryDto(
                    ev.Date,
                    ev.Type,
                    ev.Reference,
                    ev.Debit,
                    ev.Credit,
                    currentBalance,
                    ev.Notes,
                    ev.IsReversed
                ));
            }
        }

        var closingBalance = periodEntries.Count > 0 ? currentBalance : openingBalance;

        return ApiResult<CustomerStatementDto>.Ok(new CustomerStatementDto(
            customerDto,
            fromUtc,
            toUtc,
            openingBalance,
            totalDebits,
            totalCredits,
            closingBalance,
            periodEntries
        ));
    }

    private async Task<Sale?> FindSale(Guid tenantId, Guid saleId, bool noTracking)
    {
        var query = db.Sales.Where(s => s.TenantId == tenantId && s.Id == saleId)
            .Include(s => s.Customer).Include(s => s.Items).Include(s => s.Payments)
            .Include(s => s.Returns).ThenInclude(r => r.Items).AsQueryable();
        return await (noTracking ? query.AsNoTracking() : query).FirstOrDefaultAsync();
    }

    private async Task<string> Currency(Guid tenantId) =>
        (await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.BaseCurrency).FirstOrDefaultAsync())?.ToUpperInvariant() ?? "USD";

    private async Task<(string Currency, TimeZoneInfo TimeZone)> TenantContextAsync(Guid tenantId)
    {
        var tenant = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.BaseCurrency, t.TimeZoneId })
            .FirstOrDefaultAsync();
        var currency = tenant?.BaseCurrency?.ToUpperInvariant() ?? "USD";
        return (currency, ResolveTenantTimeZone(tenant?.TimeZoneId, currency));
    }

    internal static TimeZoneInfo ResolveTenantTimeZone(string? timeZoneId, string? baseCurrency)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out var configured))
        {
            return configured;
        }

        if (IsZeroDecimalCurrency(baseCurrency) &&
            TimeZoneInfo.TryFindSystemTimeZoneById("Asia/Ho_Chi_Minh", out var vnTz))
        {
            return vnTz;
        }

        return TimeZoneInfo.Utc;
    }

    private static DateTime LocalDateStartToUtc(DateTime localDate, TimeZoneInfo tz)
    {
        var unspecified = DateTime.SpecifyKind(localDate.Date, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, tz);
    }

    private static string? NormalizeImageUrl(string? value, Guid tenantId, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(value)) return null;

        var trimmed = value.Trim();

        // Allow tenant-scoped authenticated local media URLs (and normalize legacy /uploads/ paths)
        if (trimmed.StartsWith("/api/media/files/", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            if (trimmed.Contains("..", StringComparison.Ordinal)
                || trimmed.Contains('\\', StringComparison.Ordinal)
                || trimmed.IndexOfAny(['?', '#']) >= 0)
            {
                error = "Invalid image path.";
                return null;
            }

            var expectedApiPrefix = $"/api/media/files/{tenantId:D}/";
            if (trimmed.StartsWith(expectedApiPrefix, StringComparison.OrdinalIgnoreCase)
                && trimmed.Length > expectedApiPrefix.Length)
            {
                return trimmed;
            }

            var expectedLegacyPrefix = $"/uploads/tenvora/{tenantId:D}/";
            if (trimmed.StartsWith(expectedLegacyPrefix, StringComparison.OrdinalIgnoreCase)
                && trimmed.Length > expectedLegacyPrefix.Length)
            {
                return $"{expectedApiPrefix}{trimmed[expectedLegacyPrefix.Length..]}";
            }

            error = "Image path does not belong to this workspace.";
            return null;
        }

        // Otherwise require a valid HTTP(S) URL (such as Supabase Storage public URLs)
        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            error = "Image must be uploaded or a valid Supabase Storage URL.";
            return null;
        }

        try
        {
            var uri = new Uri(trimmed);
            if (!uri.IsLoopback && uri.Host.IndexOf('.') < 0)
            {
                error = "Invalid image URL.";
                return null;
            }
        }
        catch (UriFormatException)
        {
            error = "Invalid image URL.";
            return null;
        }

        return trimmed;
    }

    private static BusinessCustomerDto MapCustomer(Customer customer, string currency)
    {
        var sales = customer.Sales.Where(s => s.Status == SaleStatuses.Posted).ToList();
        var total = Money(sales.Sum(s => Math.Max(0m, s.TotalAmount - s.ReturnedAmount)));
        var paid = Money(sales.SelectMany(s => s.Payments).Where(p => !p.IsReversed).Sum(p => p.Amount));
        return new(customer.Id, customer.Name, customer.Phone, customer.Email, customer.Address, customer.Notes,
            customer.Status, currency, total, paid, Money(Math.Max(0m, total - paid)), sales.Count, customer.CreatedAt, customer.IsWalkIn, customer.UpdatedAt);
    }

    private static ProductDto MapProduct(Product p) =>
        new(p.Id, p.Name, p.Sku, p.Unit, p.DefaultPrice, p.CostPrice, p.StockQuantity, p.MinStockLevel, p.Currency, p.IsActive, p.Notes, p.CreatedAt, p.TrackInventory, p.ImageDataUrl, p.Category, p.UpdatedAt);

    private static SaleReturnDto MapSaleReturn(SaleReturn ret) => new(
        ret.Id,
        ret.SaleId,
        ret.CustomerId,
        ret.ReturnNumber,
        ret.ReturnDate,
        ret.TotalReturnAmount,
        ret.RestockInventory,
        ret.Reason,
        ret.CreatedAtUtc,
        ret.Items.Select(i => new SaleReturnItemDto(
            i.Id, i.SaleItemId, i.ProductId, i.ProductName, i.Unit, i.Quantity, i.UnitPrice, i.LineTotal)).ToList());

    private static SaleSummaryDto MapSale(Sale sale)
    {
        var activePayments = sale.Payments.Where(p => !p.IsReversed).ToList();
        var paid = Money(activePayments.Sum(p => p.Amount));
        var netTotal = Money(Math.Max(0m, sale.TotalAmount - sale.ReturnedAmount));
        var outstanding = sale.Status == SaleStatuses.Voided ? 0m : Money(Math.Max(0m, netTotal - paid));
        var paymentStatus = sale.Status == SaleStatuses.Voided ? "Voided" : outstanding == 0 ? "Paid" : paid > 0 ? "Partially paid" : "Unpaid";
        var returns = sale.Returns.Count > 0
            ? sale.Returns.OrderByDescending(r => r.ReturnDate).Select(MapSaleReturn).ToList()
            : null;
        return new(sale.Id, sale.SaleNumber, sale.CustomerId, sale.Customer?.Name ?? "Customer", sale.Currency,
            sale.TotalAmount, paid, outstanding, paymentStatus, sale.Status, sale.Notes, sale.SoldAt, sale.CreatedAt,
            sale.Items.Select(i => new SaleItemDto(i.Id, i.ProductId, i.ProductName, i.Unit, i.Quantity, i.UnitPrice, i.LineTotal, i.UnitCost)).ToList(),
            sale.Payments.OrderByDescending(p => p.PaidAt).Select(p => new BusinessPaymentDto(
                p.Id, p.SaleId, sale.SaleNumber, p.CustomerId, p.Amount, p.Currency, p.Method, p.Reference, p.Notes, p.PaidAt,
                p.IsReversed, p.ReversedAt, p.ReversalReason, p.PaymentBatchId)).ToList(),
            sale.ReplacesSaleId, sale.ReplacedBySaleId, sale.DiscountAmount, sale.DueDate, sale.ReturnedAmount, returns);
    }

    private string? ValidateProduct(string name, string unit, decimal price, string currency)
    {
        if (string.IsNullOrWhiteSpace(name)) return L("error.product_name_required");
        if (string.IsNullOrWhiteSpace(unit)) return L("error.product_unit_required");
        if (price < 0 || !HasValidMonetaryScale(price, currency))
            return L(IsZeroDecimalCurrency(currency) ? "error.product_price_vnd_invalid" : "error.product_price_invalid");
        return null;
    }

    private string? ValidateKey(string key) => string.IsNullOrWhiteSpace(key) || key.Trim().Length > 80
        ? L("error.idempotency_key_invalid")
        : null;
    private static string NormalizeMethod(string? method) => string.IsNullOrWhiteSpace(method) ? "Other" : method.Trim();
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool IsStaleVersion(DateTime currentUpdatedAt, DateTime? expectedUpdatedAtUtc)
    {
        if (!expectedUpdatedAtUtc.HasValue) return false;
        return (Utc(currentUpdatedAt) - Utc(expectedUpdatedAtUtc.Value)).Duration() > TimeSpan.FromMilliseconds(1);
    }

    private static DateTime NextUpdatedAt(DateTime current)
    {
        var now = DateTime.UtcNow;
        var minNext = Utc(current).AddMilliseconds(10);
        return now >= minNext ? now : minNext;
    }

    private static DateTime Utc(DateTime value) => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static decimal Money(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
    internal static bool IsZeroDecimalCurrency(string? currency) =>
        string.Equals(currency?.Trim(), "VND", StringComparison.OrdinalIgnoreCase);
    internal static bool HasValidMonetaryScale(decimal value, string? currency) =>
        IsZeroDecimalCurrency(currency) ? decimal.Truncate(value) == value : Scale(value) <= 4;
    internal static decimal RoundMoney(decimal value, string? currency) =>
        decimal.Round(value, IsZeroDecimalCurrency(currency) ? 0 : 4, MidpointRounding.AwayFromZero);
    private static int Scale(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0x7F;
    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
}
