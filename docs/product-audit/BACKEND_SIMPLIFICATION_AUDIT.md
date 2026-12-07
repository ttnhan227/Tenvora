# Tenvora Backend & Domain Logic Simplification Audit

**Audit ID:** `TEN-PRODUCT-UX-01`  
**Repository:** `D:\projects\Tenvora` (`main` @ `be8f196`)  
**Guiding Principle:** *Simple outside. Sophisticated inside.* Absorb accounting, stock, debt, concurrency, and audit complexity inside the ASP.NET Core domain layer so Web and Mobile UIs stay effortless and error-proof.

---

## 1. Architecture & Non-Negotiable Financial Invariants to Preserve

Tenvora's backend (`server/`) is an **operational sub-ledger** (`Customer`, `Product`, `Sale`/`SaleItem`, `Payment`, `Supplier`, `Purchase`/`PurchaseItem`, `PurchasePayment`, `StockAdjustment`, `BusinessExpense`, `RecurringExpenseTemplate` in `Data/AppDbContext.cs:11-33`) rather than a general-ledger double-entry system. Balances, receivables, payables, and profit are computed dynamically from immutable posted documents.

**Strong Foundations That MUST Be Preserved (Never Relaxed for UI Convenience):**
1. **Fail-Closed Multi-Tenant RLS (`Migrations/20261126100224_HardenTenantRlsFailClosed.cs:10-63`, `Middleware/TenantContextMiddleware.cs:12-100`)**:
   - All 21 tenant-scoped tables enforce `ENABLE ROW LEVEL SECURITY` + `FORCE ROW LEVEL SECURITY` with fail-closed `app.current_tenant_id` checks. `TenantContextMiddleware` pins a connection, sets tenant context, fails closed with `503` on error, and resets `app.current_tenant_id` to `''` in `finally`.
2. **Per-Tenant Serialized Financial Writes (`Services/FinancialWriteScope.cs:11-59`)**:
   - Transaction-scoped PostgreSQL advisory lock `pg_advisory_xact_lock(hashtextextended(tenantId, 0))` with `SET LOCAL lock_timeout = '5s'`. Prevents race conditions on stock deduction, sequential `SaleNumber`/`PurchaseNumber` generation, and balance validation.
3. **Database-Level Financial Check Constraints & Composite Tenant FKs (`Data/AppDbContext.cs:132-354`)**:
   - `numeric(18,4)` monetary/quantity precision; non-negative stock/price checks (`CK_Products_StockQuantity_NonNegative`, etc.); `TotalAmount > 0`; `Amount > 0`; composite tenant-scoped FKs (`Payment(TenantId, SaleId, CustomerId)` -> `Sale(TenantId, Id, CustomerId)` with `DeleteBehavior.Restrict`).
4. **Idempotent Financial Posting (`BusinessService.cs:240-247,628-630`, `AppDbContext.cs:187,227,267,304,337`)**:
   - Required `Idempotency-Key` + SHA-256 `RequestHash` replay/conflict detection protects flaky mobile 4G retries from double-charging or double-deducting stock.
5. **Immutable Document History & Automatic Audit Logging (`AuditLogSaveChangesInterceptor.cs:15-205`)**:
   - Sales, purchases, and payments are never hard-deleted (voided/reversed instead); EF `SaveChangesInterceptor` records `OldValue`/`NewValue` diffs with secret redaction and `Origin` (`Manual` vs `AI`).
6. **Active-User & Role-Drift Enforcement + CSRF (`Program.cs:357-438`)**:
   - Immediate `401 account_inactive` on deactivated/role-changed users; double-submit CSRF cookie protection for Web cookie sessions.

---

## 2. Complexity That MUST Remain 100% Hidden Server-Side

Small-business owners should **never** see, configure, or compute these mechanics in the UI:

| Concern | Current Server Mechanism | Rule for UI |
|---|---|---|
| **Idempotency & Retry Deduplication** | `Idempotency-Key` + `RequestHash` (`BusinessService.cs:240-247`) | Auto-generated and retried silently by API client (`_financialPost` on Mobile; Axios interceptor on Web). Never expose "Idempotency conflict" jargon. |
| **Tenant Lock & Concurrency Serialization** | `FinancialWriteScope.BeginAsync` (`FinancialWriteScope.cs:11-59`) | Never expose PostgreSQL lock codes (`55P03`). Map `write_lock_timeout` to plain Vietnamese (*"Hệ thống đang xử lý giao dịch khác, vui lòng thử lại"*). |
| **FIFO Payment Splitting** | `AccountPaymentAllocator.AllocateAsync` (`AccountPaymentAllocator.cs:230-323`) | Never show `"FIFO"` or individual suffixed keys (`:1`, `:2`). Show *"Tự động trừ từ đơn cũ nhất"* and present one cohesive payment receipt. |
| **Inventory Restoration on Void** | `VoidSaleAsync` (`BusinessService.cs:436-444`), `VoidPurchaseAsync` (`BusinessService.Expansion.cs:273-283`) | Happen automatically inside one transaction; UI simply confirms *"Tồn kho và công nợ sẽ tự động cập nhật lại"*. |
| **COGS Snapshot & Profit Math** | `SaleItem.UnitCost = product.CostPrice` (`BusinessService.cs:291`); `periodCogsAmount` (`BusinessService.Expansion.cs:454`) | Computed server-side. Both Web and Mobile display the exact same formula and explanation. |
| **Audit Trail & Append-Only Storage** | `AuditLogSaveChangesInterceptor.cs` | Never lecture users about `"append-only"` accounting in dialogs (`PaymentReversalModal.tsx:112`). |

---

## 3. Verified Backend & Domain Gaps That Currently Force UI Complexity or Manual Math

### Gap 1: No Atomic Edit / Correct (Void-and-Replace) or Partial Return API
- **Evidence:** `SalesController` and `PurchasesController` only expose `GET`, `POST`, `POST /payments`, `POST /payments/{id}/reverse`, and `POST /void`.
- **Current User Pain:** To fix a single typo (e.g., `2 kg` typed as `20 kg`, wrong unit price, or customer returning 1 of 5 items), the user must void the entire document, manually re-enter every line item from scratch, and re-record payment.
- **Recommended Server Simplification:**
  - Add `POST /api/sales/{id}/correct` and `POST /api/purchases/{id}/correct` inside a single `FinancialWriteScope`: atomically voids the original document (linking `ReplacesSaleId` / `ReplacedBySaleId` for auditability), restores stock, posts the corrected replacement document, and carries forward or adjusts the payment cleanly.
  - Phase 2: Add `POST /api/sales/{id}/returns` for partial item returns (restoring selected quantities and reducing customer debt or recording a cash refund).

### Gap 2: Stock Adjustments Require Delta Math Instead of Physical Count (`TargetQuantity`)
- **Evidence:** `CreateStockAdjustmentRequest` (`Dtos/BusinessDtos.cs:326-331`) only accepts relative `AdjustmentQuantity` (delta). Meanwhile, `UpdateProductRequest.StockQuantity` (`Dtos/BusinessDtos.cs:90`) is declared in the DTO but **silently ignored** by `UpdateProductAsync` (`BusinessService.cs:168`).
- **Current User Pain:** Mobile forces shopkeepers to calculate `actual - system` mentally (`products_screen.dart:403-482`). Web computes `target - currentStock` on the client, which is race-prone if another sale happened concurrently.
- **Recommended Server Simplification:**
  - Support optional `TargetQuantity` on `CreateStockAdjustmentRequest` (mutually exclusive with `AdjustmentQuantity`). Compute `delta = targetQuantity - product.StockQuantity` **inside `FinancialWriteScope`** so physical count is both effortless and concurrency-safe.
  - Remove the misleading unused `StockQuantity` property from `UpdateProductRequest` (or explicitly reject it with a clear message).

### Gap 3: No Walk-In / Quick Cash Sale Support Without Synthetic Customer Workarounds
- **Evidence:** `CreateSaleRequest.CustomerId` is a non-nullable required `Guid` (`Dtos/BusinessDtos.cs:100`) verified against active customers (`BusinessService.cs:249-250`).
- **Current User Pain:** Web hacks around this by creating a literal `"Khách lẻ"` customer on the client (`SalesPage.tsx:330-354`); Mobile doesn't have it at all, forcing users to pre-create a customer before their very first cash sale.
- **Recommended Server Simplification:**
  - Auto-provision a system-flagged default walk-in customer (`IsWalkIn = true`, localized display *"Khách lẻ"*) per tenant (or allow `CustomerId == null` when `PaymentAmount == TotalAmount` and resolve to the tenant's walk-in customer server-side inside `CreateSaleAsync`), while **blocking unpaid/credit sales** on walk-in customers (`PaymentAmount < TotalAmount` requires a named customer).

### Gap 4: Missing Server-Side Filters & Pagination Breaks Attention Feed & Debtor Workflows
- **Evidence:**
  - `GetDashboardAttentionItemsAsync` emits `ActionRoute: "/products?stock=out_of_stock"` and `"/products?stock=low_stock"` (`BusinessService.Expansion.cs:554,580`), **but `GET /api/products` (`ProductsController.cs:14`) has no `stock` filter parameter**.
  - `GET /api/customers` and `GET /api/suppliers` have no `hasBalance=true` filter or `sort=balance_desc`, forcing `CustomersPage.tsx:160` to sum only the current 20-row page.
  - `GET /api/sales` and `GET /api/purchases` have no `status` (`Posted`/`Voided`) or `paymentStatus` (`Unpaid`/`Partially paid`/`Paid`) query filters.
  - No `GET /api/suppliers/{id}/statement` endpoint (unlike customers at `BusinessCustomersController.cs:29-31`).
- **Recommended Server Simplification:** Add `stock` filter on `GET /api/products`, `hasBalance` + `sort` + `totalOutstanding` summary metadata on `GET /api/customers` and `GET /api/suppliers`, `status`/`paymentStatus`/`from`/`to` filters on `GET /api/sales` and `GET /api/purchases`, and `GET /api/suppliers/{id}/statement`.

### Gap 5: Hardcoded English Validation Errors & Fragile HTTP Status Inference
- **Evidence:** `BusinessService.cs`, `BusinessService.Expansion.cs`, and `AccountPaymentAllocator.cs` return hardcoded English strings (without injecting `IAppLocalizer`). `ApiResultExtensions.ToActionResult` (`Common/ApiResult.cs:39-49`) guesses `404` vs `409` via English substring matching (`Message.Contains("not found")` / `"already"`).
- **Current User Pain:** Vietnamese shopkeepers see raw English error banners whenever business validation triggers (e.g., *"Insufficient stock"*, *"Payment exceeds outstanding balance"*).
- **Recommended Server Simplification:** Return structured `ApiResult` error codes (`insufficient_stock`, `overpayment_not_allowed`, `duplicate_product_line`, etc.) with explicit HTTP status codes (not string matching) and localize messages via `IAppLocalizer` using `Accept-Language`.

### Gap 6: Account-Level Payment Reversal, Allocation & AI Multi-Sale Payment
- **Evidence:**
  - `AccountPaymentAllocator.AllocateAsync` (`AccountPaymentAllocator.cs:230-323`) creates N independent `Payment` rows (`:1`, `:2`, ...) with no shared `PaymentBatchId`. Reversing a mistaken lump-sum payment requires N separate reversal calls.
  - `AiActionService.ProposePayment` (`AiActionService.cs:559-568`) rejects multi-sale payments with `"payment_spans_multiple_sales"` instead of delegating to `RecordCustomerAccountPaymentAsync`.
  - No optional manual invoice allocation list (`Allocations: [{ SaleId, Amount }]`) and no overpayment/advance credit support (`SaleId` is non-nullable on `Payment.cs:10`).
- **Recommended Server Simplification:** Add `PaymentBatchId` (`Guid?`) on `Payment`/`PurchasePayment` + `POST /api/customers/{id}/payment-batches/{batchId}/reverse` for 1-click lump-sum reversal; wire `AiActionService` to `RecordCustomerAccountPaymentAsync`; add optional explicit `Allocations` array for paying specific invoices.

### Gap 7: Unified Stock Movement Ledger & Purchase Void Cost Side-Effect
- **Evidence:** `CreateSaleAsync` and `CreatePurchaseAsync` mutate `Product.StockQuantity` directly without writing a movement record; `StockAdjustment` only tracks manual adjustments. `VoidPurchaseAsync` (`BusinessService.Expansion.cs:241-300`) blocks voiding if stock was already sold (good safety), but never restores `Product.CostPrice` (overwritten by `CreatePurchaseAsync` at `:161-164`).
- **Recommended Server Simplification:** Expose `GET /api/products/{id}/movements` unifying `SaleItem` (-), `PurchaseItem` (+), `Void` (+/-), and `StockAdjustment` (+/-) chronologically so users can always answer *"Where did my stock go?"* without needing a separate accounting module.

### Gap 8: Merchant Profile / VietQR Bank Settings, VND Rounding & Minor Integrity Gaps
- **Evidence:**
  - `Tenant` has no bank/VietQR fields (`BankBin`, `BankAccountNumber`, `BankAccountName`), which led Web `ReceiptModal.tsx:157` to hardcode a dummy bank account (`MB-0901234567`).
  - `CreateSaleAsync`/`CreatePurchaseAsync`/`RecordPaymentAsync` allow 4 decimal places even when `BaseCurrency == "VND"` (`BusinessService.cs:634`).
  - `Product.TrackInventory` CLR default (`false`, `Product.cs:36`) mismatches DB default (`true`, `AppDbContext.cs:157`).
  - Master-data mutations (`UpdateProductAsync`, `UpdateCustomerAsync`, `UpdateSupplierAsync`) lack optimistic concurrency tokens (`xmin`/`RowVersion`) and `FinancialWriteScope`.
  - `GetDashboardAsync` (`BusinessService.Expansion.cs:426-430`) and `GetCustomersAsync` (`BusinessService.cs:27`) eagerly load full all-time `Sales -> Items -> Payments` graphs in memory (N+1/scaling risk as tenants grow).
  - `SuppliersController.RecordAccountPayment` (`:30`) omits `[EnableRateLimiting("payments-rate-limit")]`; `AiActionService.UndoAsync:300` checks `"Viewer"` instead of `"ReadOnly"`; `CreatePurchaseAsync` does not validate `product.Currency == tenantCurrency`; `RecurringExpenseTemplates` have no background worker and only create `AiAction` drafts (`BusinessService.Expansion.cs:962-979`).
- **Recommended Server Simplification:** Add optional merchant receipt/VietQR settings on `Tenant`; enforce 0-decimal rounding for `VND` monetary fields; align `Product.TrackInventory` default to `true`; add PostgreSQL `xmin` concurrency tokens on master data; aggregate dashboard/customer balances via SQL `GroupBy`/`Sum` projections; fix the minor RBAC/rate-limit/currency-check discrepancies.
