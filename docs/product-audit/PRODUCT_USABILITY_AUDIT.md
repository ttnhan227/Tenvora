# Tenvora Product Usability, GUI/Interaction, Localization & Benchmark Audit

**Audit ID:** `TEN-PRODUCT-UX-01`  
**Repository:** `D:\projects\Tenvora` (`main` @ `be8f196`)  
**Scope:** Web client (`client/`), Flutter mobile app (`mobile/`), and cross-surface product usability for Vietnamese small-business owners (market vendors, seafood/fresh-goods wholesalers, family shops transitioning from handwritten notebooks and calculators).  
**Method:** Static source-code inspection across `client/`, `mobile/`, and `server/`, supplemented by verified product documentation for competitor POS workflows. No usability test metrics or unverified competitor claims are fabricated; verified facts and design assumptions are separated explicitly.

---

## 1. Executive Maturity Assessment

Tenvora has a **strong visual identity and solid financial-safety foundation**, but its **day-to-day usability for non-technical Vietnamese small-business owners is currently blocked by high-severity interaction bugs, workflow fragmentation, and cross-platform drift**.

| Dimension | Current Maturity | Verified Evidence |
|---|---|---|
| **Visual Identity & Aesthetic Craft** | **Strong** | Warm business-notebook palette (`client/src/styles/tokens.css:1-85`, `mobile/lib/core/theme/tenvora_theme.dart:4-151`), accessible semantic status tokens, 44–48px touch targets (`UI_AUDIT.md:56,130`). |
| **Core Ledger & Safety Engine** | **Strong** | Fail-closed PostgreSQL RLS (`server/Migrations/20261126100224_HardenTenantRlsFailClosed.cs:10-63`), advisory-locked `FinancialWriteScope`, idempotency keys, immutable voids/reversals, automatic EF audit logging. |
| **Day-to-Day Counter/Field Usability** | **Weak / Friction-Heavy** | Sales creation sits inside a scrolling modal on Web (`SalesPage.tsx:734-1121`) and lacks unit-price editing on Mobile (`sales_screen.dart:441`); VND number parsing breaks on Vietnamese dots (`formatters.dart:27-41`); no inline customer/product creation during sales. |
| **Vietnamese Cultural Readiness** | **Weak / Broken in Critical Flows** | `/login` & `/register` forced to English (`App.tsx:41,119`), `OnboardingWizard` clobbers VND back to USD (`OnboardingWizard.tsx:51,204`), `businessMoney` uses browser OS locale (`businessService.ts:642-647`), accounting jargon (`FIFO`, `append-only`, `Voided`, `Phát sinh Nợ`) leaks across screens. |
| **Web ↔ Mobile Product Parity** | **Fragmented** | Major divergences in navigation, sales pricing, supplier payment, debt statements, receipt handling, and Vietnamese labels. |

---

## 2. Information Architecture, Navigation & Cognitive Load

### 2.1 Web Information Architecture (`client/src/App.tsx`, `WorkspaceNav.ts`, `DashboardLayout.tsx`)
- **4 sidebar groups, 14 navigation items** (`client/src/components/WorkspaceNav.ts:30-45`):
  1. *Today*: Home (`/dashboard`), AI Agent (`/agent`), Review Queue (`/review`)
  2. *Record book*: Sales (`/sales`), Purchases (`/purchases`), Expenses (`/expenses`), Reports (`/reports`)
  3. *Business operations*: Products (`/products`), Customers (`/customers`), Suppliers (`/suppliers`)
  4. *Business setup*: Import data (`/imports`), Team (`/team`), Record history (`/audit`), Settings (`/settings`)
- **AI Surface Overcrowding**: A new shopkeeper opening Tenvora encounters **six competing AI surfaces** before mastering basic selling and debt collection:
  1. `<ContextualAiBar />` pinned at the top of `<main>` on *every* page (`DashboardLayout.tsx:335`)
  2. `AI Agent` as the #2 item in primary navigation (`WorkspaceNav.ts:32`)
  3. `Review Queue` as the #3 item (`WorkspaceNav.ts:33`)
  4. `AiInsightCard` on `BusinessHome.tsx`
  5. Floating `AiChatDrawer` (`Ctrl+J`)
  6. `CaptureSheet` (`Scan invoice`) in Quick Actions
  - **Usability impact:** For a notebook-and-calculator shopkeeper, AI should be a quiet assistant triggered when needed, not a louder visual layer than "Bán hàng" (Sell) and "Thu nợ" (Collect debt).
- **Hidden High-Frequency Information on Dashboard**:
  - `BusinessHome.tsx` collapses `Recent activity & records` by default, hiding unpaid customer follow-ups and recent transactions behind an expand click.
  - On narrow Web viewports (`DashboardLayout.tsx:156-157,340-355`), bottom navigation fixes 5 slots to Home, Sales, Customers, Settings, and More — putting **Settings** ahead of **Products** and **Purchases** (which require 2 taps via More).
- **Missing Detail Routes**: Web has `/customers/:id` (`CustomerDetailPage.tsx`) but **no `/suppliers/:id`**, `/sales/:id`, `/purchases/:id`, or `/products/:id`.

### 2.2 Mobile Information Architecture (`mobile/lib/ui/shell/app_shell.dart`, `more_screen.dart`)
- **4-tab shell** (`app_shell.dart:11-112`): `Home` (`DashboardScreen`), `Sales` (`SalesScreen`), `Agent` (`AgentScreen`), `More` (`MoreScreen`).
  - **Usability impact:** `Agent` occupies 1 of only 4 prime bottom-bar slots, while **Customers (Debt)** and **Products (Stock)** are buried inside `More` (or Dashboard quick actions). For a Vietnamese wholesaler or market vendor checking who owes money and what stock is left dozens of times a day, Customers/Debt and Stock deserve faster reach than an AI chat tab.
- **Non-tappable Dashboard**: `DashboardScreen` (`dashboard_screen.dart:14-418`) renders 4 KPI cards (`Sales`, `Net profit`, `Customer debt`, `Supplier debt`) and up to 6 `Recent activity` items — **none of them are tappable** to drill down. Furthermore, `Dashboard.unpaidCustomers` and `Dashboard.unpaidSuppliers` are parsed from the API (`models.dart:539-542`) but **never rendered**.
- **Customer Card Tap Trap**: On `CustomersScreen` (`customers_screen.dart:176-177`), tapping a customer row opens the **Edit Contact Form** bottom sheet instead of a customer debt/activity hub; `View statement` and `Record account payment` are buried at the bottom of the edit sheet (`customers_screen.dart:518-547`). Meanwhile, `TenvoraRepository.customerDetail` (`/customers/$id/history`, `tenvora_repository.dart:204`) is implemented but never wired to UI.

---

## 3. Critical GUI, Interaction & Trust-Breaking Bugs Found

These verified code defects directly block or mislead Vietnamese small-business owners:

| Severity | Platform | Defect | Codebase Evidence | User Impact |
|---|---|---|---|---|
| **P0** | Mobile | **VND dot-separator parsing cuts amounts by 1000×** | `mobile/lib/core/utils/formatters.dart:27-41` (`numberOf`) | Typing `150.000` (standard Vietnamese thousands format) parses as **`150.0`** instead of `150000` when no comma is present. |
| **P0** | Web | **Hardcoded fake VietQR bank account on receipts** | `client/src/components/business/ReceiptModal.tsx:157` | Generates QR code for `MB-0901234567` instead of the merchant's bank account — customer transfers could go to a stranger's account! |
| **P0** | Web | **`/login` and `/register` forced to English** | `client/src/App.tsx:41,113-120` | `LanguageProvider fixedLanguage="en"` overrides `<LanguageToggle />` on auth pages, locking Vietnamese users out of Vietnamese sign-up/sign-in. |
| **P0** | Web | **Onboarding overwrites VND back to USD** | `client/src/components/OnboardingWizard.tsx:51,204,216,228,240` | Even if user selected `VND` at registration, clicking `retail`/`services`/`simple` or `Use default setup` resets workspace currency to `USD`. |
| **P0** | Mobile | **Cannot edit unit price when recording a sale** | `mobile/lib/ui/business/sales_screen.dart:441` | Hardcodes `unitPrice: l.product.defaultPrice`. Seafood/produce/wholesale vendors negotiate prices per batch/customer every day — makes mobile sales unusable for wholesale. |
| **P0** | Mobile | **`Paid now` defaults to `0` with no Paid-in-Full toggle** | `mobile/lib/ui/business/sales_screen.dart:290,445` | Every cash sale requires typing full VND figures (e.g., `1500000`) manually, or else it silently records as unpaid debt. |
| **P1** | Web | **Net Profit formula contradicts itself between Home and Reports** | `BusinessHome.tsx:182` (`vi.ts:645`) vs `ReportsPage.tsx:299` | Home labels `periodNetProfit` as `Doanh thu - (Chi phí + Nhập hàng)` while Reports labels the exact same backend field as `Doanh thu - Giá vốn - Chi phí`. Destroys financial trust. |
| **P1** | Web | **Broken `Pay supplier` flow & stale cache** | `SuppliersPage.tsx:11,59` (unused modal); `SupplierPaymentModal.tsx:96-103` (wrong query key `["business-suppliers"]`) | No Pay button on Suppliers page; paying from Dashboard/Command Palette leaves supplier & purchase balances stale. |
| **P1** | Web | **Hardcoded `"Tenvora Store"` on customer receipts, reminders & statements** | `CustomerDetailPage.tsx:570-592` | Does not pass `companyName` to `ReceiptModal`, `DebtReminderModal`, or `CustomerStatementModal`. |
| **P1** | Web | **Broken deep links & search handoffs** | `CommandPalette.tsx:216,263,321,377` (`?search=`); `BusinessHome.tsx:392` (`?debt=has_debt`) | None of `CustomersPage`, `ProductsPage`, `SalesPage`, or `PurchasesPage` read `params.get("search")` or `params.get("debt")`. |
| **P1** | Mobile | **Product photos break after saving** | `mobile/lib/ui/business/products_screen.dart:350-367` | `_photoPreview()` only decodes base64 `data:` URLs, not uploaded server `/media/...` URLs; list tiles always show a generic icon (`:182-195`). |
| **P1** | Web | **Service items (`trackInventory: false`) show red "Out of stock" badge** | `client/src/pages/business/ProductsPage.tsx:492-495,595-609` | Non-inventory services with `stockQuantity: 0` falsely trigger red `"Hết hàng"` warnings. |
| **P1** | Web & Mobile | **VND formatting breaks on English OS / locale** | Web `businessService.ts:642-647` (`undefined` locale); Mobile `formatters.dart:13-18` (no `decimalDigits: 0`) | Renders `₫125,000` or `₫150,000.00` instead of `125.000 ₫`; Mobile prefills form inputs with `"150000.0"` (`double.toString()`). |
| **P2** | Web | **Dead/half-wired UI code across business pages** | `ProductsPage.tsx:14,72-142,443` (`UnitCombobox`, bulk select without checkboxes/bar); `CustomersPage.tsx:11,454-465` (`FloatingActionBar` unrendered); `PurchasesPage.tsx:82,87` (`dueDate`, `scanInvoiceOpen` unrendered); `SalesPage.tsx:37` (`CreatableCombobox` unused) | Leaves non-functional controls (e.g., "Select all on this page" does nothing) and wastes cognitive space. |

---

## 4. Frontend & Interaction Architecture Assessment

**Verdict: Do NOT rewrite either frontend.** Both React (`client/`) and Flutter (`mobile/`) have clean, maintainable foundations (Tailwind v4 + Radix UI + TanStack Query on Web; Material 3 + `ChangeNotifier` + `Dio` + `ActionGuard` on Mobile). The current UI complexity stems primarily from **workflow design debt, inconsistent component reuse, and half-wired features**, not framework limitations.

### 4.1 Web Frontend Architecture (`client/src/`)
- **Component Fragmentation**: `components/design-system/` (`DataTable`, `FilterBar`, `StatusBadge`, `MonospaceId`) is used *only* on `UserManagement.tsx:40` and `AuditLogView.tsx:22`. All 10 business pages use `components/business/BusinessUI.tsx` plus ad-hoc filter bars, card grids, and inconsistent pagination prop contracts (`ProductsPage.tsx:632` uses `page`/`totalPages`/`totalCount` while `SalesPage.tsx:724` uses `currentPage`/`totalItems`).
- **Form & Number Entry**: No shared VND currency input component. Plain `<Input type="number">` forces users to count zeroes (`1500000` vs `15000000`) with zero thousand-separator preview. Validation is ad-hoc (`toast.error` + HTML5 `required`) rather than inline field feedback with focus-first-invalid (only `Login.tsx` and `Register.tsx` do inline field errors).
- **Modal Overload for Primary Tasks**: High-frequency tasks (recording sales in `SalesPage.tsx:734-1121`, recording purchases in `PurchasesPage.tsx:391-613`) live inside scrolling `<Dialog>` modals with non-searchable `<Select>` dropdowns, even though `CreatableCombobox` is already imported (`SalesPage.tsx:37`). Navigating to "New customer" inside the sale modal navigates away to `/customers?create=1`, discarding the in-progress sale lines.
- **State & Caching**: `apiClient.ts` (single-flight 401 refresh, CSRF double-submit) and global `QueryCache`/`MutationCache` error toasts (`App.tsx:54-81`) are well-structured. The main flaw is fragmented manual query-key invalidation (duplicate calls and typos like `["business-suppliers"]` in `SupplierPaymentModal.tsx:100`) — easily solved with a centralized `queryKeys.ts` module.

### 4.2 Mobile Frontend Architecture (`mobile/lib/`)
- **Strong Core Primitives**: `ActionGuard` (double-tap prevention), `DebouncedSearchController`, `ReceiptPhoto`, `SessionStore` (serialized secure storage), and `_financialPost` (persisted idempotency key replay on ambiguous network errors in `tenvora_repository.dart:42-96`) are genuinely strong engineering patterns.
- **Reactive Refresh Gap**: `TenvoraRepository.changes` (`tenvora_repository.dart:14-15`) is only observed by `DashboardScreen` and `SalesScreen`. Navigating back to `ProductsScreen`, `CustomersScreen`, `PurchasesScreen`, `SuppliersScreen`, `ExpensesScreen`, or `ReportsScreen` after a mutation elsewhere can show stale data until manual pull-to-refresh (and `SuppliersScreen`, `ExpensesScreen`, `ReportsScreen` don't even have `RefreshIndicator`).
- **Unsearchable Dropdowns & Unpaginated Lookups**: `SaleFormScreen` (`sales_screen.dart:320-323`) and `PurchaseFormScreen` load `allCustomers()`/`allProducts()` into plain `DropdownButtonFormField`s. With 100+ items or customers, scrolling a native dropdown without search is painfully slow on a phone.
- **Offline Reality**: There is **no offline read cache or write queue** (every screen uses live `FutureBuilder`). While full offline-first sync is a larger architectural investment (`P3`), graceful connectivity feedback, retry-safe forms, and cached recent lists are essential for wet markets and wholesale docks with weak 4G.

---

## 5. Vietnamese Localization & Cultural Usability Audit

### 5.1 Structural Localization Failures
1. **Web Dual-System Split**: `client/src/locales/vi.ts` (750 keys) is bypassed by most business pages (`ProductsPage`, `SalesPage`, `CustomersPage`, `CustomerDetailPage`, `SuppliersPage`, `PurchasesPage`, `BusinessExpensesPage`, `ReportsPage`, `OnboardingWizard`, `GettingStartedGuide`, and modals), which hardcode `isVietnamese ? "..." : "..."` ternaries. This causes divergent terminology across screens and leaves non-Vietnamese/non-English locales in English.
2. **Mobile Catalog Override Bug**: `translate(code, en, vi)` (`mobile/lib/core/localization/languages.dart:47-50`) checks `vi.json[en]` *before* the inline `vi` parameter. Consequently, `tr(context, 'Sales', 'Doanh thu')` on `DashboardScreen:168` and `ReportsScreen:142` gets overridden by `vi.json:166` (`"Sales": "Bán hàng"`), showing **"Bán hàng"** as a revenue KPI title instead of **"Doanh thu"**.
3. **Untranslated Raw English Leaks**:
   - Web: `ReceiptModal.tsx:100` (`sale.paymentStatus`: `"Paid"`/`"Unpaid"`), `CommandPalette.tsx:510,530,625,726` (`"AI Draft"`, `"Copilot"`), `ReportsPage.tsx:345,360,371` (`Gross Sales`, `COGS`, `Operating Expenses`).
   - Mobile: `sales_screen.dart:658-661` (payment methods `Cash`, `Bank transfer`), `expenses_screen.dart:166` (expense categories `Utilities`, `Rent`), `management_screens.dart:495,910,1204` (language codes `'vi'`, audit actions, import types), default unit `'item'` (`products_screen.dart:280`, `purchases_screen.dart:305`).

### 5.2 Stiff / Technical Phrasing vs. Natural Vietnamese Shopkeeper Language

Vietnamese market vendors and seafood/wholesale distributors speak in concrete, everyday trade terms—not corporate ERP or accounting textbook language.

| Current Term in Tenvora (File:Line) | Problem | Recommended Natural Vietnamese |
|---|---|---|
| `Không gian làm việc` / `Không gian` (`vi.json:26,37`) | SaaS calque ("Workspace") | **Cửa hàng** (or **Sổ cửa hàng**) |
| `Tên doanh nghiệp` (`vi.json:30`) | Sounds like a corporation | **Tên cửa hàng / hộ kinh doanh** |
| `Tiền tệ cơ sở` (`vi.ts:252`, `vi.json:36`) | Literal "Base currency" | **Đơn vị tiền tệ** |
| `Nhật ký kiểm toán` (`vi.ts:458`, `vi.json:242`) | Corporate audit jargon | **Lịch sử thao tác** |
| `Hàng đợi duyệt` (`vi.ts:650`) | Software queue jargon | **Chờ xác nhận** |
| `FIFO` (`CustomersPage.tsx:657`, `SupplierPaymentModal.tsx:146`) | Unexplained English acronym | **Tự động trừ từ đơn cũ nhất** |
| `append-only` (`PaymentReversalModal.tsx:112`) | Database jargon | **Lưu lịch sử đối chiếu, không xóa dữ liệu cũ** |
| `Đã hủy (Voided)` (`VoidDocumentModal.tsx:74`) | English leak | **Đã hủy đơn** |
| `Đảo khoản thanh toán` (`sales_screen.dart:1001`) | Confusing accounting literal | **Hủy khoản thu này** / **Hủy khoản trả này** |
| `Đã ghi sổ` (`vi.json:310`) | Formal accounting | **Hoàn tất** (or **Đã chốt**) |
| `Phát sinh Nợ (+)` / `Phát sinh tăng` (`CustomerStatementModal.tsx:151`) | Textbook accounting | **Mua chịu (+)** / **Đã trả (-)** / **Còn nợ** |
| `Mặt hàng không liên kết` (`vi.json:139`) | Technical DB term | **Hàng ngoài danh mục** |
| `Định mức tối thiểu` (`ProductsPage.tsx:265`) / `Cảnh báo khi` (`vi.json:126`) | Stiff / truncated | **Báo sắp hết khi còn dưới** |
| `Tiền mặt thực thu` (`ReportsPage.tsx:305,350`, `vi.ts:87`) | Misleading (includes bank transfer/card!) | **Tổng tiền đã thu** |
| `Mật khẩu được băm` (`vi.json:270`) | Developer jargon ("hashed") | **Mật khẩu được mã hóa bảo mật** |
| `item` default unit (`ProductsPage.tsx:697`, `products_screen.dart:280`) | English default | **Cái** / **Kg** / **Hộp** (selectable presets) |
| Mixed diacritics (`hủy`/`huỷ`, `xóa`/`xoá`, `hóa`/`hoá`) & mixed nouns (`Hàng hoá`/`Sản phẩm`/`Mặt hàng`) | Inconsistent voice | Standardize one glossary across Web + Mobile (see `TENVORA_PRODUCT_DESIGN_PRINCIPLES.md`). |

### 5.3 VND, Units & Date Formatting Rules
- **VND display**: Always `125.000 ₫` (dot thousands separator, 0 decimals, trailing `₫`) regardless of OS browser locale. Never `₫125,000.00` or `150000.0`.
- **VND input**: Format live with dot separators (`1.500.000`) and parse both `.` and `,` safely for VND (no decimal cents), plus quick denomination/shortcut chips (`Trả đủ`, `Ghi nợ toàn bộ`, `+50k`, `+100k`, `+500k`).
- **Quantities**: Support decimal weights cleanly (`0,5 kg`, `2,3 kg`, `12,5 kg` — critical for seafood, meat, produce, and wholesale goods).
- **Dates**: Standardize `dd/MM/yyyy` (e.g., `07/12/2026`) and `HH:mm dd/MM/yyyy` when Vietnamese is selected, never `MM/DD/YYYY` from `undefined` browser locale.

---

## 6. Competitor Simplicity Benchmark (Verified Observations vs. Assumptions)

To extract practical simplicity patterns without blindly copying SaaS/POS bloat, we benchmarked four established tools: **KiotViet**, **Sapo POS**, **Square POS**, and **Shopify POS**.

### Verified Product Patterns (From Public Product Documentation)
1. **KiotViet & Sapo POS (Vietnamese Retail & Wholesale Standard)**:
   - *Verified:* Debt recording is **inline and automatic during checkout**—the cashier selects a customer, enters the amount paid now, and any unpaid remainder is automatically added to customer debt (`Nợ cuối kỳ = Nợ đầu kỳ + Mua chịu - Đã trả`) without separate accounting steps.
   - *Verified:* Debt collection is a dedicated 2-step flow (pick customer → enter amount received → auto-deduct balance & print receipt).
   - *Verified:* Both emphasize zero-accounting-knowledge vocabulary (*Bán hàng*, *Khách trả*, *Còn nợ*, *Thu nợ*) and cross-device sync between counter web and owner phone.
2. **Square POS (Fast Counter Checkout)**:
   - *Verified:* Optimizes time-to-tender for non-barcoded goods using tappable item tiles, quick custom-amount entry, and contextual screen states (empty cart → item selection; non-empty cart → prominent tender buttons).
   - *Verified:* Clear structural separation between **Void** (cancel same-day mistake with manager guardrail) and **Refund/Return** (item-level checklist with a pre-checked *"Return items to inventory?"* toggle).
3. **Shopify POS (Smart Defaults & Multitasking)**:
   - *Verified:* Uses a **Smart Grid** surfacing frequent items/actions, supports 1-tap **Cart Parking** when a customer steps aside, unified search bar (SKU/name/customer), and inline approval prompts rather than full logout lockouts.

### Design Assumptions (Not Empirically Measured on Tenvora Users Yet)
- *Assumption 1:* Vietnamese wet-market and seafood wholesalers often negotiate unit prices per customer/batch on the fly and weigh items in decimals (`kg`, `thùng`, `rổ`), making editable unit price and decimal quantities non-negotiable on Mobile.
- *Assumption 2:* Sharing a concise Vietnamese receipt or debt summary via **Zalo** is more common in small Vietnamese shops than printing thermal paper or emailing PDFs.
- *Assumption 3:* Requiring a 12-character mixed-case+digit password at registration causes measurable drop-off among non-technical mobile shopkeepers (to be validated in `USER_VALIDATION_PLAN.md`, while respecting security baselines).

### Principles to Adopt for Tenvora (While Preserving Warm Notebook Identity)
- **Adopt:** Inline payment/debt toggle at checkout (`Trả đủ` / `Trả một phần` / `Ghi nợ`), 1-tap walk-in guest sale, editable unit price on Mobile, physical-count stocktake ("Tồn thực tế = X"), item-level return/correction flow, Zalo-ready debt & receipt sharing, and plain Vietnamese trade vocabulary.
- **Reject:** Generic blue/gray SaaS dashboards packed with vanity charts, multi-warehouse enterprise ERP menus, or forcing shopkeepers to learn double-entry debit/credit terminology.
