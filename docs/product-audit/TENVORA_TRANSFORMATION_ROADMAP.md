# Tenvora Product Usability & Cross-Platform Transformation Roadmap

**Audit ID:** `TEN-PRODUCT-UX-01`  
**Repository:** `D:\projects\Tenvora` (`main` @ `be8f196`)  
**Execution Strategy:** Ship **one complete end-to-end business workflow at a time** across Backend + Web + Mobile, validating each milestone with real Vietnamese small-business owners rather than building isolated partial screens.

---

## Priority Overview

- **P0 — Trust, Financial Safety & Vietnamese Entry Blockers:** Fix bugs that cause wrong money amounts, fake QR transfers, broken Vietnamese onboarding, or blocked daily selling.
- **P1 — Core Daily Workflows (Sales, Debt/Payments, Stock, Corrections):** Make the 5 most frequent daily shopkeeper jobs effortless and consistent across Web and Mobile.
- **P2 — Purchasing, Reporting, Navigation Clarity & Vietnamese Copy Unification:** Complete Supplier parity, clean up navigation/AI clutter, unify localization & formulas, and fix half-wired Web/Mobile UI.
- **P3 — Growth & Scale Enhancements:** Partial returns/credit notes, invoice discounts/due dates/aging, product categories, query performance scaling, and resilient mobile caching.

---

## P0 — Trust, Financial Safety & Vietnamese Entry Blockers

### `TEN-UX-001` — Fix Mobile VND Number Parsing & Cross-Platform VND/Date Formatting
- **Problem Statement:** Mobile `numberOf()` parses Vietnamese thousands-dotted input (`"150.000"`) as `150.0` (1000× financial error), prefills VND fields with `"150000.0"`, and displays `₫150,000.00` in English locale. Web `businessMoney()` and `.toLocaleDateString()` use `undefined` OS locale instead of Tenvora's selected language.
- **Codebase Evidence:** `mobile/lib/core/utils/formatters.dart:13-41`; `mobile/lib/ui/business/products_screen.dart:283,286,289`; `mobile/lib/ui/business/sales_screen.dart:719`; `client/src/services/businessService.ts:642-647`; `client/src/contexts/LanguageContext.tsx:125-158`; `server/Services/BusinessService.cs:634`.
- **Expected User Benefit:** Vietnamese shopkeepers enter and read VND amounts (`150.000 ₫`) and dates (`07/12/2026`) accurately without losing zeroes or misreading totals.
- **Frontend Impact:**
  - *Web:* Route all business pages through `LanguageContext.formatCurrency`/`formatDate` (or pass explicit `vi-VN`/`en-US` locale); add shared formatted VND `<CurrencyInput>` with live dot separators.
  - *Mobile:* Fix `numberOf()` to treat `.` as thousands separator for VND; set `decimalDigits: 0` for VND in `money()`; strip `.0` from initial form text; add `TextInputFormatter` for VND.
- **Backend Impact:** Enforce 0-decimal rounding/validation for monetary fields when `tenant.BaseCurrency == "VND"` in `BusinessService.cs` and `AccountPaymentAllocator.cs`.
- **DB Impact:** None (`numeric(18,4)` retained for multi-currency compatibility).
- **Dependencies:** None.
- **Risks:** Non-VND tenants (`USD`/`EUR`) still need 2-decimal parsing; guard VND-specific 0-decimal rules strictly by `currency == "VND"`.
- **Acceptance Criteria:** Typing `150.000` or `150000` in Mobile VND fields parses to `150000`; VND displays as `150.000 ₫` on both Web & Mobile regardless of OS locale; no `.0` prefilled in VND inputs.
- **Relevant Tests:** New unit tests in `mobile/test/formatters_test.dart`, `client/src/lib/__tests__/currency.test.ts`, and `server.Tests` VND rounding test.

### `TEN-UX-002` — Remove Hardcoded Fake VietQR Bank Account & Pass Real Shop Identity to Receipts/Statements
- **Problem Statement:** Web `ReceiptModal` generates a VietQR payment image pointing to a hardcoded dummy account (`MB-0901234567`). `CustomerDetailPage` omits `companyName`, printing `"Tenvora Store"` on receipts, debt reminders, and statements.
- **Codebase Evidence:** `client/src/components/business/ReceiptModal.tsx:100,157`; `client/src/pages/business/CustomerDetailPage.tsx:570-592`.
- **Expected User Benefit:** Eliminates risk of customers transferring money to an invalid/stranger bank account and ensures every printed/shared receipt shows the merchant's real shop name and bank details.
- **Frontend Impact:**
  - *Web:* Remove hardcoded `MB-0901234567`; only render VietQR when tenant has configured `bankBin` + `bankAccountNumber`; add Merchant Bank/VietQR fields in `SettingsPage`; pass real `companyName` from `CustomerDetailPage`; translate `sale.paymentStatus` in `ReceiptModal`.
  - *Mobile:* Expose same Merchant Bank/VietQR fields in `SettingsScreen` (foundation for Mobile receipt sharing in `TEN-UX-009`).
- **Backend Impact:** Add nullable `BankBin`, `BankAccountNumber`, `BankAccountName`, `ReceiptFooter` on `Tenant` + `PUT /api/auth/workspace` / `Settings` DTOs.
- **DB Impact:** Additive nullable columns migration on `Tenants` table (zero downtime, backward-compatible).
- **Dependencies:** None.
- **Risks:** Validate `BankBin` / account number format to prevent malformed QR URLs.
- **Acceptance Criteria:** VietQR is hidden when unconfigured and uses tenant's saved bank details when configured; zero occurrences of `0901234567` or fallback `"Tenvora Store"` when tenant has a company name.
- **Relevant Tests:** `server.Tests` settings update test; Web Vitest test for `ReceiptModal` (configured vs unconfigured VietQR); Playwright check on receipt preview.

### `TEN-UX-003` — Fix Vietnamese Language & VND Defaults in Auth and Onboarding (Web + Mobile)
- **Problem Statement:** Web forces `/login` and `/register` to English (`fixedLanguage="en"`), and `OnboardingWizard` overwrites `VND` back to `USD` on business-type selection. Mobile defaults Registration currency to `USD` regardless of Vietnamese language.
- **Codebase Evidence:** `client/src/App.tsx:41,113-120`; `client/src/components/OnboardingWizard.tsx:51,204,216,228,240`; `mobile/lib/ui/auth/auth_screen.dart:25`; `mobile/lib/ui/auth/onboarding_screen.dart:135-136`.
- **Expected User Benefit:** A Vietnamese shopkeeper can sign up and complete setup entirely in Vietnamese with `VND` preserved from start to finish in under 2 minutes.
- **Frontend Impact:**
  - *Web:* Remove `fixedLanguage="en"` for `/login` and `/register` so `<LanguageToggle />` works; initialize `OnboardingWizard` currency from user's existing `baseCurrency` (defaulting to `VND` when `lang === "vi"`); stop overwriting currency on business-type clicks; skip re-asking `companyName` if already set.
  - *Mobile:* Default Register currency to `VND` when `languageCode == 'vi'`; avoid re-asking already-populated fields in `OnboardingScreen`; add Forgot Password entry point or guidance.
- **Backend Impact:** None (or persist `onboardingGuideDismissed` if desired).
- **DB Impact:** None.
- **Dependencies:** None.
- **Risks:** Public marketing pages (`/`, `/privacy`, `/terms`) can remain English if intended, while `/login` and `/register` respect user language.
- **Acceptance Criteria:** Registering in Vietnamese on Web or Mobile keeps Vietnamese UI and `VND` currency through onboarding into the dashboard without resetting to `USD`.
- **Relevant Tests:** Playwright E2E registration + onboarding test in `vi`; Flutter widget test for `AuthScreen` + `OnboardingScreen` in `vi`.

### `TEN-UX-004` — Unblock Daily Selling on Mobile & Web (Editable Unit Price, Paid-in-Full Default, Walk-In Guest, Searchable Pickers)
- **Problem Statement:** Mobile `SaleFormScreen` hardcodes `unitPrice: l.product.defaultPrice` (blocking negotiated/wholesale pricing), defaults `Paid now` to `0`, has no Walk-in Guest shortcut, duplicates lines on re-add (causing backend rejection), and shows English payment methods. Web uses unsearchable `<Select>` dropdowns inside a scrolling modal and loses cart state when clicking "New customer".
- **Codebase Evidence:** `mobile/lib/ui/business/sales_screen.dart:290,320-323,344-414,441,445,658-661`; `client/src/pages/business/SalesPage.tsx:37,216-238,330-354,734-1121`; `server/Services/BusinessService.cs:235-236,249-250`.
- **Expected User Benefit:** Shopkeepers and seafood/produce wholesalers can record a cash or credit sale in under 15 seconds on either Web or Mobile, including negotiated prices and walk-in customers.
- **Frontend Impact:**
  - *Mobile:* Add editable `Unit price` & inline quantity +/- stepper per line; auto-merge duplicate product additions; add 3-way `Trả đủ` (default) / `Trả một phần` / `Ghi nợ` toggle; add 1-tap `Khách lẻ` walk-in default; replace unsearchable dropdowns with searchable bottom-sheet pickers showing current stock; translate payment methods (`tr(context, ...)`).
  - *Web:* Wire `CreatableCombobox` (already imported at `:37`) for searchable Customer/Product pickers with inline `+ Tạo nhanh` (no route navigation that discards cart); add optional cash *"Khách đưa → Tiền thối"* helper; consider full-page/drawer counter layout on desktop.
- **Backend Impact:** Auto-provision or support `IsWalkIn` default walk-in customer on `CreateSaleAsync` (blocking credit sales on walk-in customers so debt always attaches to a real named customer).
- **DB Impact:** Additive nullable/boolean `IsWalkIn` column on `Customers` (default `false`).
- **Dependencies:** `TEN-UX-001`.
- **Risks:** Ensure credit sales (`PaymentAmount < TotalAmount`) cannot be posted to the walk-in customer; enforce server-side.
- **Acceptance Criteria:** On both Web and Mobile, a user can record a walk-in cash sale in ≤4 taps/clicks with edited unit price and zero manual full-amount typing; adding the same item twice increments quantity cleanly.
- **Relevant Tests:** `server.Tests` walk-in cash vs credit rejection test; Flutter widget test for `SaleFormScreen` (price edit, paid-in-full default, duplicate merge); Playwright E2E sale flow test.

---

## P1 — Core Daily Workflows (Debt, Stock, Corrections & Server Filters)

### `TEN-UX-005` — Customer Debt Hub, Server-Backed Debtor Filters & Working Deep Links
- **Problem Statement:** Mobile has no Customer Detail Hub (tapping a customer opens the Edit form and buries Statement/Payment); Dashboard `unpaidCustomers` is ignored on Mobile; Web `/customers?debt=has_debt` and `CommandPalette ?search=` deep links are ignored; Web customer receivables KPI only sums the current 20-row page.
- **Codebase Evidence:** `mobile/lib/ui/business/customers_screen.dart:176-177,518-547`; `mobile/lib/data/tenvora_repository.dart:204`; `mobile/lib/ui/dashboard/dashboard_screen.dart:181-186`; `client/src/pages/business/CustomersPage.tsx:62,160`; `client/src/pages/business/BusinessHome.tsx:392`; `client/src/components/CommandPalette.tsx:216,263,321,377`; `server/Services/BusinessService.cs:27`.
- **Expected User Benefit:** Owners immediately see who owes money, tap straight into a Customer Hub to collect debt or send a Zalo reminder, and trust total receivables across all pages.
- **Frontend Impact:**
  - *Mobile:* Create `CustomerDetailScreen` (using existing `repository.customerDetail`) showing prominent `Còn nợ`, 3 quick actions (`Thu nợ`, `Bán hàng`, `Nhắc nợ / Gọi`), and transaction timeline; add `Đang nợ` filter chip on `CustomersScreen`; make Dashboard KPI cards tappable and surface top unpaid customers.
  - *Web:* Read `?debt=has_debt` and `?search=` query params across Customers, Products, Sales, Purchases; display server-returned total receivables instead of page-only sum; add Edit Customer button on `CustomerDetailPage`.
- **Backend Impact:** Add `hasBalance=true`, `sort=balance_desc`, and `totalOutstanding` metadata to `GET /api/customers` and `GET /api/suppliers`.
- **DB Impact:** None.
- **Dependencies:** `TEN-UX-001`.
- **Risks:** Ensure `totalOutstanding` respects tenant RLS and `status=Active` filter consistently.
- **Acceptance Criteria:** Tapping "Khách đang nợ" on Home opens the filtered debtor list on both Web and Mobile; tapping a customer opens their debt hub with 1-tap `Thu nợ`; Command Palette search deep links prefill list search.
- **Relevant Tests:** `server.Tests` pagination + `hasBalance` + `totalOutstanding` test; Flutter widget test for `CustomerDetailScreen`; Playwright E2E deep-link test.

### `TEN-UX-006` — Atomic Transaction Correction ("Sửa đơn" / Void-and-Replace) & Consistent Void UX
- **Problem Statement:** Neither Web nor Mobile allows editing a mistaken sale or purchase; fixing 1 wrong quantity requires voiding the entire document and re-typing all lines. Mobile voids hardcode `reversePayments: true` and `reason: 'Voided from mobile'` with no user reason input.
- **Codebase Evidence:** `server/Services/BusinessService.cs:411-451`; `server/Services/BusinessService.Expansion.cs:241-300`; `mobile/lib/ui/business/sales_screen.dart:790-814`; `mobile/lib/ui/business/purchases_screen.dart:862-886`; `client/src/components/business/VoidDocumentModal.tsx:21-160`.
- **Expected User Benefit:** Shopkeepers can fix a typo on a sale/purchase in seconds without losing all line items, while preserving immutable audit history and accurate stock/debt.
- **Frontend Impact:**
  - *Web & Mobile:* Add **"Sửa đơn"** action on posted Sales/Purchases that opens the sale/purchase form prefilled with existing lines and submits to `POST /api/{sales|purchases}/{id}/correct`; unify Void dialog on Mobile to include optional reason input and payment-reversal toggle; add Void/Correct actions on Web `CustomerDetailPage`.
- **Backend Impact:** Implement `POST /api/sales/{id}/correct` and `POST /api/purchases/{id}/correct` inside one `FinancialWriteScope`: atomically voids original (linking `ReplacesId`/`ReplacedById`), restores stock, posts replacement document, and reconciles payment. Also add `PaymentBatchId` on `AccountPaymentAllocator` + `POST /api/customers/{id}/payment-batches/{batchId}/reverse` for 1-click lump-sum payment reversal.
- **DB Impact:** Additive nullable `ReplacesSaleId`/`ReplacesPurchaseId` and `PaymentBatchId` columns with indexes.
- **Dependencies:** `TEN-UX-004`.
- **Risks:** Guard against correcting a purchase whose received stock has already been sold (reuse existing `StockQuantity < totalQuantity` check).
- **Acceptance Criteria:** Correcting a 5-item sale updates stock, customer debt, and payment atomically in 1 submission, marks old sale `Đã thay thế / Đã hủy`, and links old ↔ new in audit history.
- **Relevant Tests:** `server.Tests` atomic correction & rollback tests (stock insufficient, payment carryover, idempotency); Web & Mobile integration tests.

### `TEN-UX-007` — Physical-Count Stock Check (`TargetQuantity`), Low-Stock Filter & Unified Stock History
- **Problem Statement:** Mobile stock adjustment forces mental `+/-` delta math and hides timestamps in history; neither platform can filter Products by `Sắp hết` / `Hết hàng` despite `AttentionFeed` linking to `/products?stock=low_stock`; stock history omits sales/purchases; Web shows red `"Hết hàng"` on `trackInventory: false` services; Mobile product photos fail on saved URLs.
- **Codebase Evidence:** `server/Dtos/BusinessDtos.cs:90,326-331`; `server/Controllers/ProductsController.cs:14`; `server/Services/BusinessService.Expansion.cs:554,580`; `mobile/lib/ui/business/products_screen.dart:182-195,322-367,403-535`; `client/src/pages/business/ProductsPage.tsx:492-495,595-609`.
- **Expected User Benefit:** Shopkeepers check low stock in 1 tap, enter the actual counted weight/quantity directly without doing subtraction, and see a clear timeline of every stock change.
- **Frontend Impact:**
  - *Mobile:* Default stock check dialog to **"Tồn thực tế"** (`targetQuantity`) with 6 Vietnamese reason chips; move `Kiểm kho` button to product card/detail (not buried at bottom of Edit sheet); fix `_photoPreview` to render server `/media/...` URLs (reuse `ReceiptPhoto` logic) and add camera capture; show timestamps in stock history; add `Sắp hết` / `Hết hàng` filter chips.
  - *Web:* Wire `?stock=low_stock|out_of_stock` filter on `ProductsPage`; send `targetQuantity` to backend instead of client-computed delta; fix false `"Hết hàng"` badge when `trackInventory === false`.
- **Backend Impact:** Add optional `TargetQuantity` on `CreateStockAdjustmentRequest` (compute delta inside `FinancialWriteScope`); add `stock=low_stock|out_of_stock` filter on `GET /api/products`; add `GET /api/products/{id}/movements` unifying sales, purchases, voids, and adjustments; align `Product.TrackInventory` CLR default to `true`.
- **DB Impact:** None.
- **Dependencies:** `TEN-UX-001`.
- **Risks:** Ensure `TargetQuantity >= 0` validation prevents negative stock.
- **Acceptance Criteria:** Entering actual count `18` when system has `20` records a `-2` adjustment safely under concurrency; `/products?stock=low_stock` filters accurately across pages; non-tracked services never display "Out of stock".
- **Relevant Tests:** `server.Tests` `TargetQuantity` concurrency & `stock` filter tests; Flutter widget tests for stock check & URL photo rendering; Playwright check on low-stock filter.

### `TEN-UX-008` — Localize Backend Validation Errors & Replace Substring HTTP Status Mapping
- **Problem Statement:** `BusinessService` and `AccountPaymentAllocator` return hardcoded English validation errors to Vietnamese users, and `ApiResultExtensions.ToActionResult` infers `404`/`409` via English substring matching.
- **Codebase Evidence:** `server/Services/BusinessService.cs` (validation returns); `server/Services/AccountPaymentAllocator.cs:283-284`; `server/Common/ApiResult.cs:39-49`.
- **Expected User Benefit:** Every validation error (insufficient stock, payment exceeds balance, duplicate SKU) appears in clear, polite, actionable Vietnamese on both Web and Mobile.
- **Frontend Impact:** Minimal — existing `apiErrors.ts` (Web) and `showMessage` (Mobile) automatically display localized server messages and error codes.
- **Backend Impact:** Inject `IAppLocalizer` into `BusinessService` and `AccountPaymentAllocator`; add explicit `StatusCode` / `ErrorCode` enum on `ApiResult` instead of `Message.Contains("not found")`.
- **DB Impact:** None.
- **Dependencies:** None.
- **Risks:** Update existing `server.Tests` assertions that match exact English error strings (prefer asserting error codes).
- **Acceptance Criteria:** Requests with `Accept-Language: vi` return Vietnamese messages for all `BusinessService` and `AccountPaymentAllocator` validation failures; zero English substring status inference in `ApiResult.cs`.
- **Relevant Tests:** `server.Tests` localization tests (`Accept-Language: vi` vs `en`) for stock, payment, and void errors.

### `TEN-UX-009` — Mobile Receipt View & Cross-Platform Zalo/OS Share (Receipts & Debt Reminders)
- **Problem Statement:** Mobile has zero receipt preview/share and zero debt reminder flow; Web `CustomerStatementModal` has no date filter and uses raw `window.print()`.
- **Codebase Evidence:** `mobile/pubspec.yaml` (no share/print package); `mobile/lib/ui/business/sales_screen.dart` (no receipt widget); `mobile/lib/ui/business/customers_screen.dart:564-767`; `client/src/components/business/ReceiptModal.tsx:33`; `client/src/components/business/DebtReminderModal.tsx:18-154`.
- **Expected User Benefit:** Shopkeepers on Mobile can tap "Gửi phiếu bán hàng" or "Nhắc nợ" and send a clean Vietnamese summary straight to a customer's Zalo in 2 taps.
- **Frontend Impact:**
  - *Mobile:* Add Receipt Preview sheet on `SaleDetailScreen` and post-sale confirmation (showing shop name, items, total, paid/remaining, configured VietQR); add 1-tap Copy / native OS Share (`share_plus`) for receipts, customer statements, and polite debt reminders; fix cramped 3-col VND grid on `CustomerStatementScreen` and add `Thu nợ` button.
  - *Web:* Add date-range filter to `CustomerStatementModal`; use clean print window (matching `reportGenerator.ts`) instead of raw `window.print()`.
- **Backend Impact:** None (uses merchant settings from `TEN-UX-002`).
- **DB Impact:** None.
- **Dependencies:** `TEN-UX-002`, `TEN-UX-005`.
- **Risks:** Keep receipt share text concise and cleanly formatted for Zalo chat bubbles.
- **Acceptance Criteria:** Both Web and Mobile generate identical plain-Vietnamese receipts and debt reminders with real shop name and optional VietQR.
- **Relevant Tests:** Flutter widget test for receipt & statement rendering at 320px/1.5× scale; Web Vitest test for `DebtReminderModal` & `CustomerStatementModal`.

---

## P2 — Purchasing Parity, Navigation Simplification, Copy Unification & Dead-Code Cleanup

### `TEN-UX-010` — Complete Supplier & Purchasing Parity (Web + Mobile + Backend)
- **Problem Statement:** Web `SuppliersPage` lacks a Pay button despite importing `SupplierPaymentModal`; `SupplierPaymentModal` invalidates wrong cache key `["business-suppliers"]`; Web `PurchasesPage` per-purchase Pay modal lacks payment method selector and says `"owes:"` for payables; Mobile lacks supplier account payment, supplier statement, and `Paid/Outstanding` summary on `PurchaseDetailScreen`; Backend lacks `GET /api/suppliers/{id}/statement`.
- **Codebase Evidence:** `client/src/pages/business/SuppliersPage.tsx:11,59,296`; `client/src/components/business/SupplierPaymentModal.tsx:96-103`; `client/src/pages/business/PurchasesPage.tsx:82,87,429,614-661`; `mobile/lib/ui/business/suppliers_screen.dart:9-409`; `mobile/lib/ui/business/purchases_screen.dart:747-813`; `server/Controllers/SuppliersController.cs:30`.
- **Expected User Benefit:** Paying suppliers and tracking supplier debt works just as smoothly and reliably as customer debt on both Web and Mobile.
- **Frontend Impact:**
  - *Web:* Render `Trả nợ NCC` button + `SupplierPaymentModal` on `SuppliersPage`; fix cache invalidation via centralized `queryKeys.ts`; add `Trả đủ / Trả một phần / Ghi nợ NCC` 3-way toggle & payment method selector on `PurchasesPage`; add `/suppliers/:id` detail/statement view; fix inverted `"owes:"` label.
  - *Mobile:* Add `SupplierDetailScreen` + `SupplierStatementScreen` + account-level `Trả nợ NCC` action; add `Paid`/`Outstanding` card on `PurchaseDetailScreen`; add `RefreshIndicator` to `SuppliersScreen`.
- **Backend Impact:** Add `GET /api/suppliers/{id}/statement`; add `[EnableRateLimiting("payments-rate-limit")]` on `SuppliersController.RecordAccountPayment`; validate `product.Currency == tenantCurrency` in `CreatePurchaseAsync`; wire `AiActionService.ProposePayment` to `RecordCustomerAccountPaymentAsync` for multi-sale debt payments.
- **DB Impact:** None.
- **Dependencies:** `TEN-UX-001`, `TEN-UX-005`.
- **Risks:** None.
- **Acceptance Criteria:** Paying a supplier from `SuppliersPage` or Mobile updates supplier and purchase balances immediately with zero stale cache; supplier statement works on both platforms.
- **Relevant Tests:** `server.Tests` supplier statement test; Playwright E2E supplier payment test; Flutter widget test for `SupplierDetailScreen`.

### `TEN-UX-011` — Simplify Navigation Hierarchy, Declutter AI Surfaces & Fix Net Profit Contradiction
- **Problem Statement:** Six competing AI surfaces crowd Web screens (`ContextualAiBar` on every page); Mobile devotes 1 of 4 bottom tabs to `Agent` while hiding Customers/Debt and Products inside `More`; Web `BusinessHome` and `ReportsPage` display contradictory Net Profit formulas; Mobile `DashboardScreen` mislabels `Sales` KPI as `"Bán hàng"` and mixes accrued `Purchases` into `Cash movement`; Mobile screens miss `TenvoraRepository.changes` reactivity.
- **Codebase Evidence:** `client/src/components/DashboardLayout.tsx:156-157,335`; `client/src/pages/business/BusinessHome.tsx:182`; `client/src/pages/business/ReportsPage.tsx:299`; `mobile/lib/ui/shell/app_shell.dart:11-112`; `mobile/lib/ui/dashboard/dashboard_screen.dart:168,255`; `mobile/lib/core/localization/languages.dart:47-50`.
- **Expected User Benefit:** Shopkeepers land on a calm, focused notebook workspace where daily actions (`Bán hàng`, `Khách hàng / Sổ nợ`, `Mặt hàng / Kho`) are 1 tap away, AI is available without nagging, and profit numbers make total sense.
- **Frontend Impact:**
  - *Web:* Remove persistent `<ContextualAiBar />` from top of every page (keep header AI button `Ctrl+J` and optional sidebar entry); expand `Recent activity / Cần xử lý` on `BusinessHome` by default; fix `BusinessHome.tsx:182` Net Profit subtitle to `Doanh thu - Giá vốn - Chi phí`; replace Settings in mobile-web bottom nav with Products or Customers.
  - *Mobile:* Reorder 4-tab bottom bar to **Trang chủ / Bán hàng / Khách hàng / Thêm** (move AI Agent to AppBar sparkle button + `More`); fix `languages.dart` key collision so KPI displays `"Doanh thu"`; separate `Cash movement` from accrued `Purchases`; subscribe remaining screens to `repository.changes` + add `RefreshIndicator` to `ExpensesScreen` & `ReportsScreen`.
- **Backend Impact:** None.
- **DB Impact:** None.
- **Dependencies:** `TEN-UX-005`.
- **Risks:** Update Playwright/Flutter navigation tests that assert the old Mobile tab order or `ContextualAiBar`.
- **Acceptance Criteria:** Identical Net Profit formula and labels across Web Home, Web Reports, Mobile Home, and Mobile Reports; Customers/Debt reachable in 1 tap on Mobile; all Mobile list screens refresh automatically after mutations.
- **Relevant Tests:** Update `client/e2e` nav & dashboard assertions; update `mobile/test/dashboard_responsiveness_test.dart` & shell nav tests.

### `TEN-UX-012` — Unify Canonical Vietnamese Glossary & Clean Up Dead/Half-Wired Web UI
- **Problem Statement:** Business pages on Web bypass `vi.ts` with inline `isVietnamese` ternaries; accounting/tech jargon (`FIFO`, `append-only`, `Voided`, `Phát sinh Nợ`, `Không gian làm việc`, `Nhật ký kiểm toán`) leaks across Web & Mobile; Mobile has untranslated English dropdowns/categories and double-space AI consent key mismatch; Web has dead bulk-selection/filter code on `ProductsPage`, `CustomersPage`, `PurchasesPage`.
- **Codebase Evidence:** `client/src/locales/vi.ts`; `mobile/lib/core/localization/vi.json`; `mobile/lib/ui/agent/agent_screen.dart:42`; `mobile/lib/ui/business/expenses_screen.dart:166`; `client/src/pages/business/ProductsPage.tsx:14,72-142,443`; `client/src/pages/business/CustomersPage.tsx:11,454-465`.
- **Expected User Benefit:** Consistent, warm, everyday Vietnamese across every button, modal, and platform, with zero broken/dead buttons.
- **Frontend Impact:**
  - *Web:* Migrate inline `isVietnamese` ternaries in business pages/modals into `locales/vi.ts` & `en.ts` following `TENVORA_PRODUCT_DESIGN_PRINCIPLES.md` Section 3; standardize pagination & filter bar components; remove or complete dead `"Select all on this page"` / `FloatingActionBar` / unused state; introduce centralized `queryKeys.ts`.
  - *Mobile:* Apply canonical glossary to `vi.json`; fix `agent_screen.dart:42` double space; wrap `ExpensesScreen` categories, `ImportScreen` record types, `SettingsScreen` language label, and `AuditScreen` actions in `tr()`; run `py -3.12 mobile/tool/generate_language_catalog.py --check`.
- **Backend Impact:** None.
- **DB Impact:** None.
- **Dependencies:** `TEN-UX-008`, `TEN-UX-011`.
- **Risks:** Keep all 7 language catalogs in parity (`en`, `vi`, `es`, `fr`, `de`, `pt-BR`, `id`).
- **Acceptance Criteria:** Zero occurrences of `FIFO`, `append-only`, `(Voided)`, `Mật khẩu được băm`, or untranslated payment/expense categories in Vietnamese mode; `generate_language_catalog.py --check` passes; zero dead buttons.
- **Relevant Tests:** `py -3.12 mobile/tool/generate_language_catalog.py --check`; Vitest locale/copy suite (also resolves the 3 baseline AI copy failures noted in `UI_AUDIT.md:72`).

---

## P3 — Growth, Completeness & Scale

### `TEN-UX-013` — Partial Sales Returns, Order Discounts, Sale Due Dates & Aging Report
- **Problem Statement:** Shopkeepers cannot record partial returns (e.g., 1 returned seafood crate out of 5), cannot enter negotiated order discounts without distorting unit price, and cannot track real invoice due dates or 30/60/90-day debt aging.
- **Codebase Evidence:** `server/Dtos/BusinessDtos.cs:99-106`; `server/Services/BusinessService.Expansion.cs:662-664` (hardcoded `AgeDays >= 30`).
- **Expected User Benefit:** Handles real-world wholesale returns, discounts, and credit terms cleanly.
- **Frontend Impact:** Return-item checklist modal (with pre-checked *"Cộng lại vào tồn kho"* toggle), optional Discount field on Sales, optional Due Date, and simple Debt Aging summary on Reports.
- **Backend Impact:** Add `DiscountAmount`, `DueDate` on `Sale`; add `SaleReturn` entity & `POST /api/sales/{id}/returns`; add aging buckets endpoint.
- **DB Impact:** Additive columns on `Sales` + new tenant-RLS-protected `SaleReturns`/`SaleReturnItems` tables.
- **Dependencies:** `TEN-UX-006`.
- **Risks:** Must preserve RLS policies and `FinancialWriteScope` invariants on new return tables.
- **Acceptance Criteria:** Partial return restores selected stock and reduces customer balance atomically; aging report reflects real `DueDate`.
- **Relevant Tests:** `server.Tests` RLS + partial return + aging tests; Web & Mobile E2E tests.

### `TEN-UX-014` — Product Categories, Custom Report Date Ranges & Mobile Export
- **Problem Statement:** Catalogs with >50 items have no categories; Reports lack custom date pickers and Mobile has zero report export.
- **Codebase Evidence:** `server/Domain/Entities/Product.cs`; `client/src/pages/business/ReportsPage.tsx`; `mobile/lib/ui/management/management_screens.dart:16-247`.
- **Expected User Benefit:** Faster item lookup for large catalogs and flexible monthly/weekly profit exports on phone and desktop.
- **Frontend Impact:** Category chips on Products (Web & Mobile); unified period presets + custom `Từ ngày – Đến ngày` on Reports; Mobile PDF/CSV summary share.
- **Backend Impact:** Nullable `Category` column + `GET /api/products/categories`; `from`/`to` query params on `GET /api/business-dashboard` and `GET /api/sales`/`/purchases` (`status`/`paymentStatus` filters).
- **DB Impact:** Additive nullable `Category` column on `Products`.
- **Dependencies:** `TEN-UX-009`.
- **Risks:** None.
- **Acceptance Criteria:** Users filter products by category and export custom-date P&L summaries on both Web and Mobile.
- **Relevant Tests:** `server.Tests` query filter tests; Web/Mobile widget & E2E tests.

### `TEN-UX-015` — Backend Query Scaling, Optimistic Concurrency & Resilient Mobile Caching
- **Problem Statement:** `GetDashboardAsync` and `GetCustomersAsync` load full all-time entity graphs into memory; master-data updates lack concurrency tokens (`xmin`); Mobile has zero local read cache for weak-4G markets.
- **Codebase Evidence:** `server/Services/BusinessService.Expansion.cs:426-430`; `server/Services/BusinessService.cs:27`; `server/Data/AppDbContext.cs` (no `RowVersion`/`xmin`); `mobile/lib/data/tenvora_repository.dart`.
- **Expected User Benefit:** Fast screen loads even after thousands of sales, safe multi-staff edits, and graceful resilience in low-signal wet markets.
- **Frontend Impact:** Mobile lightweight read cache (e.g., last-fetched Products/Customers/Dashboard snapshot with subtle *"Đang ngoại tuyến — hiển thị dữ liệu gần nhất"* banner).
- **Backend Impact:** Replace eager all-time `Include` graphs with SQL `GroupBy`/`Sum` projections; configure PostgreSQL `xmin` concurrency tokens on `Product`, `Customer`, `Supplier`; fix `AiActionService.UndoAsync:300` `"Viewer"` -> `"ReadOnly"` typo; add optional background processor or direct-post option for `RecurringExpenseTemplates`.
- **DB Impact:** None (`xmin` is a built-in PostgreSQL system column).
- **Dependencies:** `TEN-UX-005`.
- **Risks:** Verify SQL aggregation results match existing in-memory calculations across edge cases (voided docs, reversed payments).
- **Acceptance Criteria:** Dashboard/customer query latency stays flat with 10,000+ sales; concurrent master-data edits return clean `409` conflict; Mobile shows cached catalog/balances gracefully when signal drops.
- **Relevant Tests:** `server.Tests` projection parity & concurrency conflict tests; Flutter offline-fallback widget test.
