using System.ComponentModel.DataAnnotations;
using Tenvora.Api.Common;

namespace Tenvora.Api.Dtos;

public record BusinessCustomerDto(
    Guid Id,
    string Name,
    string? Phone,
    string? Email,
    string? Address,
    string? Notes,
    string Status,
    string Currency,
    decimal TotalSales,
    decimal TotalPaid,
    decimal OutstandingBalance,
    int SalesCount,
    DateTime CreatedAt,
    bool IsWalkIn = false,
    DateTime? UpdatedAt = null
);

public record BusinessCustomerDetailDto(
    BusinessCustomerDto Customer,
    List<SaleSummaryDto> Sales,
    List<BusinessPaymentDto> Payments
);

public record CreateBusinessCustomerRequest(
    [Required, MaxLength(200)] string Name,
    [MaxLength(50)] string? Phone,
    [OptionalEmailAddress, MaxLength(200)] string? Email,
    [MaxLength(300)] string? Address,
    [MaxLength(1000)] string? Notes,
    bool IsWalkIn = false
);

public record UpdateBusinessCustomerRequest(
    [Required, MaxLength(200)] string Name,
    [MaxLength(50)] string? Phone,
    [OptionalEmailAddress, MaxLength(200)] string? Email,
    [MaxLength(300)] string? Address,
    [MaxLength(1000)] string? Notes,
    [RegularExpression("Active|Archived")] string Status = "Active",
    DateTime? ExpectedUpdatedAtUtc = null
);

public record ProductDto(
    Guid Id,
    string Name,
    string? Sku,
    string Unit,
    decimal DefaultPrice,
    decimal CostPrice,
    decimal StockQuantity,
    decimal? MinStockLevel,
    string Currency,
    bool IsActive,
    string? Notes,
    DateTime CreatedAt,
    bool TrackInventory = false,
    string? ImageDataUrl = null,
    string? Category = null,
    DateTime? UpdatedAt = null
);

public record RecordDeletionResultDto(
    Guid RecordId,
    string RecordName,
    bool DeletedPermanently,
    bool Archived
);

public record CreateProductRequest(
    [Required, MaxLength(200)] string Name,
    [MaxLength(100)] string? Sku,
    [Required, MaxLength(40)] string Unit,
    decimal DefaultPrice,
    [MaxLength(1000)] string? Notes = null,
    decimal CostPrice = 0m,
    decimal StockQuantity = 0m,
    decimal? MinStockLevel = null,
    bool TrackInventory = false,
    string? ImageDataUrl = null,
    [MaxLength(80)] string? Category = null
);

public record UpdateProductRequest(
    [Required, MaxLength(200)] string Name,
    [MaxLength(100)] string? Sku,
    [Required, MaxLength(40)] string Unit,
    decimal DefaultPrice,
    bool IsActive = true,
    [MaxLength(1000)] string? Notes = null,
    decimal? CostPrice = null,
    decimal? StockQuantity = null,
    decimal? MinStockLevel = null,
    bool? TrackInventory = null,
    string? ImageDataUrl = null,
    bool RemoveImage = false,
    [MaxLength(80)] string? Category = null,
    DateTime? ExpectedUpdatedAtUtc = null
);

public record CreateSaleItemRequest(Guid ProductId, decimal Quantity, decimal? UnitPrice = null);

public record CreateSaleRequest(
    Guid? CustomerId,
    [MinLength(1)] List<CreateSaleItemRequest> Items,
    decimal PaymentAmount = 0m,
    [MaxLength(50)] string PaymentMethod = "Other",
    [MaxLength(1000)] string? Notes = null,
    DateTime? SoldAt = null,
    bool IsWalkIn = false,
    decimal DiscountAmount = 0m,
    DateTime? DueDate = null
);

public record CreateSaleReturnItemRequest(Guid SaleItemId, decimal Quantity);

public record CreateSaleReturnRequest(
    [MinLength(1)] List<CreateSaleReturnItemRequest> Items,
    bool RestockInventory = true,
    [MaxLength(500)] string? Reason = null,
    DateTime? ReturnDate = null
);

public record SaleReturnItemDto(
    Guid Id,
    Guid SaleItemId,
    Guid ProductId,
    string ProductName,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal
);

public record SaleReturnDto(
    Guid Id,
    Guid SaleId,
    Guid CustomerId,
    string ReturnNumber,
    DateTime ReturnDate,
    decimal TotalReturnAmount,
    bool RestockInventory,
    string? Reason,
    DateTime CreatedAtUtc,
    List<SaleReturnItemDto> Items
);

public record DebtAgingBucketDto(
    string Key,
    string Label,
    decimal Amount,
    int InvoiceCount
);

public record DebtAgingCustomerDto(
    Guid CustomerId,
    string CustomerName,
    string? Phone,
    decimal TotalBalance,
    decimal OverdueAmount,
    int MaxDaysOverdue,
    int OpenInvoiceCount
);

public record DebtAgingReportDto(
    string Currency,
    DateTime AsOfUtc,
    decimal TotalReceivables,
    decimal TotalOverdue,
    List<DebtAgingBucketDto> Buckets,
    List<DebtAgingCustomerDto> TopOverdueCustomers
);

public record RecordBusinessPaymentRequest(
    decimal Amount,
    [MaxLength(50)] string Method = "Other",
    [MaxLength(200)] string? Reference = null,
    [MaxLength(1000)] string? Notes = null,
    DateTime? PaidAt = null
);

public record RecordCustomerAccountPaymentRequest(
    decimal Amount,
    [MaxLength(50)] string Method = "Other",
    [MaxLength(200)] string? Reference = null,
    [MaxLength(1000)] string? Notes = null,
    DateTime? PaidAt = null
);

public record CustomerAccountPaymentResultDto(
    decimal TotalAmountPaid,
    decimal TotalAllocated,
    decimal RemainingBalance,
    List<SaleSummaryDto> AffectedSales,
    Guid? PaymentBatchId = null
);

public record ReversePaymentBatchResultDto(
    Guid PaymentBatchId,
    int ReversedCount,
    decimal TotalReversedAmount,
    List<SaleSummaryDto> AffectedSales
);

public record CorrectSaleRequest(
    Guid? CustomerId,
    [MinLength(1)] List<CreateSaleItemRequest> Items,
    decimal PaymentAmount = 0m,
    [MaxLength(50)] string PaymentMethod = "Other",
    [MaxLength(1000)] string? Notes = null,
    DateTime? SoldAt = null,
    bool IsWalkIn = false,
    [MaxLength(500)] string? Reason = null,
    decimal DiscountAmount = 0m,
    DateTime? DueDate = null
);

public record CorrectPurchaseRequest(
    Guid SupplierId,
    [MinLength(1)] List<CreatePurchaseItemRequest> Items,
    decimal PaymentAmount = 0m,
    [MaxLength(50)] string PaymentMethod = "Other",
    [MaxLength(1000)] string? Notes = null,
    DateTime? PurchasedAt = null,
    string? InvoiceImageDataUrl = null,
    DateTime? DueDate = null,
    [MaxLength(500)] string? Reason = null
);

public record SaleItemDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal? UnitCost = null
);

public record BusinessPaymentDto(
    Guid Id,
    Guid SaleId,
    string SaleNumber,
    Guid CustomerId,
    decimal Amount,
    string Currency,
    string Method,
    string? Reference,
    string? Notes,
    DateTime PaidAt,
    bool IsReversed = false,
    DateTime? ReversedAt = null,
    string? ReversalReason = null,
    Guid? PaymentBatchId = null
);

public record SaleSummaryDto(
    Guid Id,
    string SaleNumber,
    Guid CustomerId,
    string CustomerName,
    string Currency,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingBalance,
    string PaymentStatus,
    string Status,
    string? Notes,
    DateTime SoldAt,
    DateTime CreatedAt,
    List<SaleItemDto> Items,
    List<BusinessPaymentDto> Payments,
    Guid? ReplacesSaleId = null,
    Guid? ReplacedBySaleId = null,
    decimal DiscountAmount = 0m,
    DateTime? DueDate = null,
    decimal ReturnedAmount = 0m,
    List<SaleReturnDto>? Returns = null
);

public record SupplierDto(Guid Id, string Name, string? Phone, string? Email, string? Address, string? Notes,
    string Status, string Currency, decimal TotalPurchases, decimal TotalPaid, decimal OutstandingBalance,
    int PurchaseCount, DateTime CreatedAt, int? PaymentTermsDays = null, DateTime? UpdatedAt = null);

public record SupplierDetailDto(SupplierDto Supplier, List<PurchaseDto> Purchases, List<PurchasePaymentDto> Payments);

public record CreateSupplierRequest([Required, MaxLength(200)] string Name, [MaxLength(50)] string? Phone = null,
    [OptionalEmailAddress, MaxLength(200)] string? Email = null, [MaxLength(300)] string? Address = null, [MaxLength(1000)] string? Notes = null,
    int? PaymentTermsDays = null);

public record UpdateSupplierRequest([Required, MaxLength(200)] string Name, [MaxLength(50)] string? Phone = null,
    [OptionalEmailAddress, MaxLength(200)] string? Email = null, [MaxLength(300)] string? Address = null, [MaxLength(1000)] string? Notes = null,
    [RegularExpression("Active|Archived")] string Status = "Active", int? PaymentTermsDays = null, DateTime? ExpectedUpdatedAtUtc = null);

public record CreatePurchaseItemRequest([MaxLength(200)] string Description, [MaxLength(40)] string Unit,
    decimal Quantity, decimal UnitCost, Guid? ProductId = null);

public record CreatePurchaseRequest(Guid SupplierId, [MinLength(1)] List<CreatePurchaseItemRequest> Items,
    decimal PaymentAmount = 0m, [MaxLength(50)] string PaymentMethod = "Other",
    [MaxLength(1000)] string? Notes = null, DateTime? PurchasedAt = null,
    string? InvoiceImageDataUrl = null, DateTime? DueDate = null);

public record RecordPurchasePaymentRequest(decimal Amount, [MaxLength(50)] string Method = "Other",
    [MaxLength(200)] string? Reference = null, [MaxLength(1000)] string? Notes = null, DateTime? PaidAt = null);

public record RecordSupplierAccountPaymentRequest(
    decimal Amount,
    [MaxLength(50)] string Method = "Other",
    [MaxLength(200)] string? Reference = null,
    [MaxLength(1000)] string? Notes = null,
    DateTime? PaidAt = null
);

public record SupplierAccountPaymentResultDto(
    decimal TotalAmountPaid,
    decimal TotalAllocated,
    decimal RemainingBalance,
    List<PurchaseDto> AffectedPurchases,
    Guid? PaymentBatchId = null
);

public record DashboardAttentionItemDto(
    string Id,
    string Type,
    string Severity,
    string Title,
    string Subtitle,
    int Count,
    string ActionLabel,
    string? ActionRoute = null,
    string? ActionKey = null,
    object? Metadata = null
);

public record DashboardInsightDto(
    string Id,
    string Type,
    string Headline,
    string Detail,
    string? Trend = null,
    decimal? MetricValue = null
);

public record PurchaseItemDto(Guid Id, Guid? ProductId, string Description, string Unit, decimal Quantity,
    decimal UnitCost, decimal LineTotal);

public record PurchasePaymentDto(
    Guid Id,
    Guid PurchaseId,
    string PurchaseNumber,
    Guid SupplierId,
    decimal Amount,
    string Currency,
    string Method,
    string? Reference,
    string? Notes,
    DateTime PaidAt,
    bool IsReversed = false,
    DateTime? ReversedAt = null,
    string? ReversalReason = null,
    Guid? PaymentBatchId = null
);

public record PurchaseDto(Guid Id, string PurchaseNumber, Guid SupplierId, string SupplierName, string Currency,
    decimal TotalAmount, decimal PaidAmount, decimal OutstandingBalance, string PaymentStatus, string Status,
    string? Notes, DateTime PurchasedAt, DateTime CreatedAt, List<PurchaseItemDto> Items,
    List<PurchasePaymentDto> Payments, string? InvoiceImageDataUrl = null, DateTime? DueDate = null,
    Guid? ReplacesPurchaseId = null, Guid? ReplacedByPurchaseId = null);

public record CreateBusinessExpenseRequest([Required, MaxLength(50)] string Category, decimal Amount,
    DateTime? ExpenseDate = null, [MaxLength(1000)] string? Description = null,
    string? ReceiptImageDataUrl = null);

public record UpdateBusinessExpenseRequest([Required, MaxLength(50)] string Category, decimal Amount,
    DateTime? ExpenseDate = null, [MaxLength(1000)] string? Description = null,
    string? ReceiptImageDataUrl = null, bool RemoveReceiptImage = false);

public record BusinessExpenseDto(Guid Id, string Category, decimal Amount, string Currency, string? Description,
    DateTime ExpenseDate, DateTime CreatedAt, string? ReceiptImageDataUrl = null);

public record BusinessActivityDto(string Type, Guid Id, string Title, string Detail, decimal Amount, DateTime OccurredAt);

public record BusinessDashboardDto(
    string Currency,
    decimal TodaySales,
    decimal TodayPayments,
    decimal TodayPurchases,
    decimal TodaySupplierPayments,
    decimal TodayExpenses,
    decimal OutstandingCustomers,
    decimal OutstandingSuppliers,
    List<BusinessCustomerDto> UnpaidCustomers,
    List<SupplierDto> UnpaidSuppliers,
    List<BusinessActivityDto> RecentActivity,
    string Period = "today",
    decimal PeriodSales = 0m,
    decimal PeriodCogs = 0m,
    decimal PeriodPayments = 0m,
    decimal PeriodPurchases = 0m,
    decimal PeriodSupplierPayments = 0m,
    decimal PeriodExpenses = 0m,
    decimal PeriodNetProfit = 0m,
    decimal PeriodGrossProfit = 0m,
    decimal InventoryValuation = 0m
);

public record ReversePaymentRequest(
    [MaxLength(500)] string? Reason = null
);

public record VoidSaleRequest(
    bool ReversePayments = true,
    [MaxLength(500)] string? Reason = null
);

public record VoidPurchaseRequest(
    bool ReversePayments = true,
    [MaxLength(500)] string? Reason = null
);

public record StockAdjustmentDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string Unit,
    decimal QuantityBefore,
    decimal AdjustmentQuantity,
    decimal QuantityAfter,
    string Reason,
    string? Notes,
    Guid? UserId,
    DateTime AdjustedAt,
    DateTime CreatedAt
);

public record CreateStockAdjustmentRequest(
    Guid ProductId,
    decimal AdjustmentQuantity,
    [Required, MaxLength(50)] string Reason,
    [MaxLength(500)] string? Notes = null,
    decimal? TargetQuantity = null
);

public record ProductStockMovementDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string Unit,
    string Type,
    decimal QuantityDelta,
    decimal? QuantityBefore,
    decimal? QuantityAfter,
    string Reference,
    string? Reason,
    string? Notes,
    DateTime OccurredAt
);

public record PagedResult<T>(
    List<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages,
    decimal? TotalOutstanding = null
);

public record CustomerStatementEntryDto(
    DateTime Date,
    string Type,
    string Reference,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance,
    string? Notes,
    bool IsReversed = false
);

public record CustomerStatementDto(
    BusinessCustomerDto Customer,
    DateTime? From,
    DateTime? To,
    decimal OpeningBalance,
    decimal TotalDebits,
    decimal TotalCredits,
    decimal ClosingBalance,
    List<CustomerStatementEntryDto> Entries
);

public record SupplierStatementEntryDto(
    DateTime Date,
    string Type,
    string Reference,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance,
    string? Notes,
    bool IsReversed = false
);

public record SupplierStatementDto(
    SupplierDto Supplier,
    DateTime? From,
    DateTime? To,
    decimal OpeningBalance,
    decimal TotalDebits,
    decimal TotalCredits,
    decimal ClosingBalance,
    List<SupplierStatementEntryDto> Entries
);

public record RecurringExpenseTemplateDto(
    Guid Id,
    string Category,
    decimal Amount,
    string Currency,
    string? Description,
    string Frequency,
    DateTime NextDueDate,
    bool IsActive,
    DateTime? LastGeneratedAt,
    DateTime CreatedAt,
    DateTime? UpdatedAt
);

public record CreateRecurringExpenseTemplateRequest(
    string Category,
    decimal Amount,
    string Frequency,
    DateTime NextDueDate,
    string? Description = null,
    string? Currency = null
);

public record UpdateRecurringExpenseTemplateRequest(
    string? Category = null,
    decimal? Amount = null,
    string? Frequency = null,
    DateTime? NextDueDate = null,
    string? Description = null,
    bool? IsActive = null
);

public record ProcessRecurringExpensesResultDto(
    int ProcessedCount,
    int DraftsCreatedCount,
    List<Guid> CreatedActionIds
);

public record ProductSmartDefaultsDto(
    Guid ProductId,
    Guid? UsualSupplierId,
    string? UsualSupplierName,
    decimal? LastUnitCost,
    decimal DefaultPrice,
    string Unit
);

public record SupplierSmartDefaultsDto(
    Guid SupplierId,
    int? PaymentTermsDays,
    string? UsualPaymentMethod,
    DateTime DefaultDueDate
);

