using Tenvora.Api.Common;
using Tenvora.Api.Dtos;
using Tenvora.Dtos;

namespace Tenvora.Api.Services;

public interface IBusinessService
{
    Task<ApiResult<List<BusinessCustomerDto>>> GetCustomersAsync(Guid tenantId, string? search, string? status, bool? hasBalance = null, string? sort = null);
    Task<ApiResult<PagedResult<BusinessCustomerDto>>> GetCustomersPagedAsync(Guid tenantId, string? search, string? status, int page, int pageSize, bool? hasBalance = null, string? sort = null);
    Task<ApiResult<BusinessCustomerDetailDto>> GetCustomerAsync(Guid tenantId, Guid customerId);
    Task<ApiResult<CustomerStatementDto>> GetCustomerStatementAsync(Guid tenantId, Guid customerId, DateTime? from, DateTime? to);
    Task<ApiResult<BusinessCustomerDto>> CreateCustomerAsync(Guid tenantId, CreateBusinessCustomerRequest request);
    Task<ApiResult<BusinessCustomerDto>> UpdateCustomerAsync(Guid tenantId, Guid customerId, UpdateBusinessCustomerRequest request);
    Task<ApiResult<RecordDeletionResultDto>> DeleteCustomerAsync(Guid tenantId, Guid customerId);

    Task<ApiResult<List<ProductDto>>> GetProductsAsync(Guid tenantId, string? search, bool? active, string? stock = null, string? category = null);
    Task<ApiResult<PagedResult<ProductDto>>> GetProductsPagedAsync(Guid tenantId, string? search, bool? active, int page, int pageSize, string? stock = null, string? category = null);
    Task<ApiResult<ProductDto>> GetProductAsync(Guid tenantId, Guid productId);
    Task<ApiResult<ProductDto>> CreateProductAsync(Guid tenantId, CreateProductRequest request);
    Task<ApiResult<ProductDto>> UpdateProductAsync(Guid tenantId, Guid productId, UpdateProductRequest request);
    Task<ApiResult<RecordDeletionResultDto>> DeleteProductAsync(Guid tenantId, Guid productId);

    Task<ApiResult<StockAdjustmentDto>> CreateStockAdjustmentAsync(Guid tenantId, Guid? userId, CreateStockAdjustmentRequest request, string? idempotencyKey = null);
    Task<ApiResult<List<StockAdjustmentDto>>> GetStockAdjustmentsAsync(Guid tenantId, Guid? productId);
    Task<ApiResult<List<ProductStockMovementDto>>> GetProductMovementsAsync(Guid tenantId, Guid productId);

    Task<ApiResult<List<SaleSummaryDto>>> GetSalesAsync(Guid tenantId, string? search, Guid? customerId, DateTime? from, DateTime? to, string? status = null, string? paymentStatus = null);
    Task<ApiResult<PagedResult<SaleSummaryDto>>> GetSalesPagedAsync(Guid tenantId, string? search, Guid? customerId, DateTime? from, DateTime? to, int page, int pageSize, string? status = null, string? paymentStatus = null);
    Task<ApiResult<SaleSummaryDto>> GetSaleAsync(Guid tenantId, Guid saleId);
    Task<ApiResult<SaleSummaryDto>> CreateSaleAsync(Guid tenantId, string idempotencyKey, CreateSaleRequest request);
    Task<ApiResult<SaleSummaryDto>> RecordPaymentAsync(Guid tenantId, Guid saleId, string idempotencyKey, RecordBusinessPaymentRequest request);
    Task<ApiResult<SaleSummaryDto>> ReverseSalePaymentAsync(Guid tenantId, Guid saleId, Guid paymentId, Guid? userId, ReversePaymentRequest request);
    Task<ApiResult<SaleSummaryDto>> VoidSaleAsync(Guid tenantId, Guid saleId, Guid? userId = null, VoidSaleRequest? request = null);
    Task<ApiResult<SaleSummaryDto>> CorrectSaleAsync(Guid tenantId, Guid saleId, Guid? userId, string idempotencyKey, CorrectSaleRequest request);
    Task<ApiResult<SaleReturnDto>> CreateSaleReturnAsync(Guid tenantId, Guid saleId, Guid? userId, string idempotencyKey, CreateSaleReturnRequest request);
    Task<ApiResult<DebtAgingReportDto>> GetDebtAgingReportAsync(Guid tenantId);

    Task<ApiResult<CustomerAccountPaymentResultDto>> RecordCustomerAccountPaymentAsync(Guid tenantId, Guid customerId, string idempotencyKey, RecordCustomerAccountPaymentRequest request);
    Task<ApiResult<ReversePaymentBatchResultDto>> ReverseCustomerPaymentBatchAsync(Guid tenantId, Guid customerId, Guid batchId, Guid? userId, ReversePaymentRequest? request = null);

    Task<ApiResult<List<SupplierDto>>> GetSuppliersAsync(Guid tenantId, string? search, string? status, bool? hasBalance = null, string? sort = null);
    Task<ApiResult<PagedResult<SupplierDto>>> GetSuppliersPagedAsync(Guid tenantId, string? search, string? status, int page, int pageSize, bool? hasBalance = null, string? sort = null);
    Task<ApiResult<SupplierDetailDto>> GetSupplierAsync(Guid tenantId, Guid supplierId);
    Task<ApiResult<SupplierStatementDto>> GetSupplierStatementAsync(Guid tenantId, Guid supplierId, DateTime? from, DateTime? to);
    Task<ApiResult<SupplierDto>> CreateSupplierAsync(Guid tenantId, CreateSupplierRequest request);
    Task<ApiResult<SupplierDto>> UpdateSupplierAsync(Guid tenantId, Guid supplierId, UpdateSupplierRequest request);
    Task<ApiResult<RecordDeletionResultDto>> DeleteSupplierAsync(Guid tenantId, Guid supplierId);

    Task<ApiResult<List<PurchaseDto>>> GetPurchasesAsync(Guid tenantId, string? search, Guid? supplierId, DateTime? from, DateTime? to, string? status = null, string? paymentStatus = null);
    Task<ApiResult<PagedResult<PurchaseDto>>> GetPurchasesPagedAsync(Guid tenantId, string? search, Guid? supplierId, DateTime? from, DateTime? to, int page, int pageSize, string? status = null, string? paymentStatus = null);
    Task<ApiResult<PurchaseDto>> GetPurchaseAsync(Guid tenantId, Guid purchaseId);
    Task<ApiResult<PurchaseDto>> CreatePurchaseAsync(Guid tenantId, string idempotencyKey, CreatePurchaseRequest request);
    Task<ApiResult<PurchaseDto>> RecordPurchasePaymentAsync(Guid tenantId, Guid purchaseId, string idempotencyKey, RecordPurchasePaymentRequest request);
    Task<ApiResult<PurchaseDto>> ReversePurchasePaymentAsync(Guid tenantId, Guid purchaseId, Guid paymentId, Guid? userId, ReversePaymentRequest request);
    Task<ApiResult<PurchaseDto>> VoidPurchaseAsync(Guid tenantId, Guid purchaseId, Guid? userId = null, VoidPurchaseRequest? request = null);
    Task<ApiResult<PurchaseDto>> CorrectPurchaseAsync(Guid tenantId, Guid purchaseId, Guid? userId, string idempotencyKey, CorrectPurchaseRequest request);
    Task<ApiResult<SupplierAccountPaymentResultDto>> RecordSupplierAccountPaymentAsync(Guid tenantId, Guid supplierId, string idempotencyKey, RecordSupplierAccountPaymentRequest request);
    Task<ApiResult<List<string>>> GetDistinctProductUnitsAsync(Guid tenantId);
    Task<ApiResult<List<string>>> GetDistinctProductCategoriesAsync(Guid tenantId);
    Task<ApiResult<List<DashboardAttentionItemDto>>> GetDashboardAttentionItemsAsync(Guid tenantId);
    Task<ApiResult<List<DashboardInsightDto>>> GetDashboardInsightsAsync(Guid tenantId);

    Task<ApiResult<List<BusinessExpenseDto>>> GetBusinessExpensesAsync(Guid tenantId, string? search, string? category, DateTime? from, DateTime? to);
    Task<ApiResult<PagedResult<BusinessExpenseDto>>> GetBusinessExpensesPagedAsync(Guid tenantId, string? search, string? category, DateTime? from, DateTime? to, int page, int pageSize);
    Task<ApiResult<BusinessExpenseDto>> CreateBusinessExpenseAsync(Guid tenantId, string idempotencyKey, CreateBusinessExpenseRequest request);
    Task<ApiResult<BusinessExpenseDto>> UpdateBusinessExpenseAsync(Guid tenantId, Guid expenseId, UpdateBusinessExpenseRequest request);
    Task<ApiResult> DeleteBusinessExpenseAsync(Guid tenantId, Guid expenseId);
    Task<ApiResult<BusinessDashboardDto>> GetDashboardAsync(Guid tenantId, string? period = "today", DateTime? from = null, DateTime? to = null);

    Task<ApiResult<List<RecurringExpenseTemplateDto>>> GetRecurringExpenseTemplatesAsync(Guid tenantId, CancellationToken ct = default);
    Task<ApiResult<RecurringExpenseTemplateDto>> CreateRecurringExpenseTemplateAsync(Guid tenantId, Guid userId, CreateRecurringExpenseTemplateRequest request, CancellationToken ct = default);
    Task<ApiResult<RecurringExpenseTemplateDto>> UpdateRecurringExpenseTemplateAsync(Guid tenantId, Guid templateId, UpdateRecurringExpenseTemplateRequest request, CancellationToken ct = default);
    Task<ApiResult<bool>> DeleteRecurringExpenseTemplateAsync(Guid tenantId, Guid templateId, CancellationToken ct = default);
    Task<ApiResult<ProcessRecurringExpensesResultDto>> ProcessDueRecurringExpensesAsync(Guid tenantId, Guid userId, CancellationToken ct = default);

    Task<ApiResult<ProductSmartDefaultsDto>> GetProductSmartDefaultsAsync(Guid tenantId, Guid productId, Guid? supplierId = null, CancellationToken ct = default);
    Task<ApiResult<SupplierSmartDefaultsDto>> GetSupplierSmartDefaultsAsync(Guid tenantId, Guid supplierId, CancellationToken ct = default);


    Task<ApiResult<SearchResultDto>> OmniSearchAsync(Guid tenantId, string? query, int limitPerCategory = 6, CancellationToken ct = default);
}