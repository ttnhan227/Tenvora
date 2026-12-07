# Tenvora End-to-End Business Workflow & Cross-Platform Consistency Audit

**Audit ID:** `TEN-PRODUCT-UX-01`  
**Repository:** `D:\projects\Tenvora` (`main` @ `be8f196`)  
**Guiding Principle:** *One product, two platform-native interfaces.* Web (desktop keyboard/table efficiency) and Mobile (touch-first, one-handed counter/field speed) must share identical business rules, calculations, Vietnamese terminology, permissions, and document states.

---

## 1. Cross-Platform Web vs. Mobile Comparison Matrix

| Workflow | Web (`client/`) Status | Mobile (`mobile/`) Status | Key Divergences & Gaps |
|---|---|---|---|
| **1. Onboarding & Setup** | **Implemented (Broken VN/VND)** | **Implemented (USD default)** | Web forces `/login` & `/register` to English (`App.tsx:119`) and `OnboardingWizard` resets VND→USD (`OnboardingWizard.tsx:51,204`). Mobile defaults Register currency to USD (`auth_screen.dart:25`). Neither has Forgot Password on Mobile; Web has `GettingStartedGuide`, Mobile does not. |
| **2. Product Management** | **Implemented (No categories)** | **Implemented (Broken photo reload)** | Both lack categories & multi-unit conversion. Web has CSV export & live margin %; Mobile lacks camera capture (gallery-only `products_screen.dart:322`) and `_photoPreview` fails on saved server URLs (`products_screen.dart:350-367`). Web falsely badges `trackInventory: false` items as "Out of stock" (`ProductsPage.tsx:492`). |
| **3. Inventory & Stock Checks** | **Partially Implemented** | **Partially Implemented** | Web `StockAdjustmentModal` supports **"Set actual count"** + 7 reason presets + global history; Mobile only supports **manual `+/-` delta math** + free-text reason + per-product history without timestamps (`products_screen.dart:403-535`). Neither has a low-stock filter or unified stock ledger (sales + purchases + adjustments). |
| **4. Recording Sales** | **Implemented (Modal POS)** | **Implemented (Severe wholesale gaps)** | Web has Walk-in Guest button, Paid/Partial/Unpaid toggle, editable unit price, Hold/Park order, barcode/SKU quick-add. Mobile has **NONE** of these: unit price is **uneditable** (`sales_screen.dart:441`), `Paid now` defaults to `0`, no walk-in shortcut, no stock count in dropdown, duplicate lines on re-add. Neither supports discounts, tax, or sale date picker. |
| **5. Customer Management** | **Implemented** | **Implemented (Buried detail)** | Web has dedicated `CustomerDetailPage` (`/customers/:id`) and debt filter (`All`/`With debt`/`Settled`). Mobile has **no detail hub**—tapping a customer opens the Edit sheet (`customers_screen.dart:176`), burying Statement & Pay Account at the bottom; no debt filter. |
| **6. Customer Debt Tracking** | **Implemented (No aging)** | **Partially Implemented** | Web has `CustomerStatementModal` (no date filter) + `DebtReminderModal` (Zalo/SMS/Copy, but hardcoded `"Tenvora Store"`). Mobile has `CustomerStatementScreen` (has date filter, cramped 3-col VND grid, no share/export, no Pay button) and **no debt reminder**. Mobile Dashboard ignores `unpaidCustomers`. |
| **7. Recording Payments** | **Implemented (FIFO only)** | **Implemented (No supplier account pay)** | Both support per-sale & customer account FIFO payments. Web exposes `"FIFO"` jargon; Web `PurchasesPage` payment modal lacks method selector (`PurchasesPage.tsx:614-661`); Mobile lacks supplier account payment (`SuppliersScreen`) and payment reference/notes/date. Neither supports manual invoice allocation or overpayments/advances. |
| **8. Purchasing & Replenishment** | **Implemented (Broken supplier pay)** | **Implemented (No supplier statement)** | Web `SuppliersPage` omits Pay button despite importing `SupplierPaymentModal` (`SuppliersPage.tsx:11`); `SupplierPaymentModal` invalidates wrong cache key. Mobile has camera invoice photo (`ReceiptPhoto`), Web has upload only. Both lack supplier detail/statement page, purchase date picker, and low-stock reorder flow. |
| **9. Receipts & Corrections** | **Partially Implemented (Critical QR bug)** | **Partially Implemented (No receipts)** | Web has `ReceiptModal` (hardcoded fake VietQR `MB-0901234567`, untranslated `paymentStatus`), `VoidDocumentModal` (with reason + reversePayments toggle), `PaymentReversalModal`. Mobile has **no receipt view/print/share at all**, and voids hardcode `reversePayments: true` + `reason: 'Voided from mobile'` (`sales_screen.dart:790`). Neither supports **editing** or **partial returns**. |
| **10. Overview & Reporting** | **Implemented (Formula bug)** | **Partially Implemented (No export)** | Web Home & Reports contradict each other on Net Profit formula (`BusinessHome.tsx:182` vs `ReportsPage.tsx:299`). Web has CSV/HTML/Print A4 PDF export; Mobile has **zero export**, non-tappable KPIs, and mixes accrued `Purchases` inside `Cash movement` (`dashboard_screen.dart:255`). Neither has custom date range or aging/inventory valuation reports. |

---

## 2. Detailed Workflow-by-Workflow Audit (All 10 Core Workflows)

### Workflow 1: Onboarding & Initial Setup
- **User Objective:** Create a shop account in Vietnamese, set VND once, and reach the first real task (add first product or record first sale) in under 2 minutes.
- **Current Web Sequence:** `/register` (forced English via `App.tsx:119`; requires Company, Email, ≥12-char mixed password, Currency defaulting to VND) → Auto-opens non-dismissible 3-step `OnboardingWizard` (`OnboardingWizard.tsx:41-465`) where choosing `retail`/`services`/`simple` silently overwrites VND→USD (`:204,216,240`) → `/dashboard` with `GettingStartedGuide` (dismiss resets on reload).
- **Current Mobile Sequence:** `AuthScreen` (`auth_screen.dart:12-368`; Register defaults Currency to `USD` at `:25`; ≥12-char password) → `OnboardingScreen` (`onboarding_screen.dart:8-187`; Company, Name, Phone, Business Type, Currency) → `AppShell` (`DashboardScreen`, no starter guide).
- **Divergences & Friction:** Web locks auth pages to English; both platforms default/reset currency to USD; 12-char mixed-case+digit password causes friction on mobile keyboards; users must re-enter company name and currency across Register *and* Onboarding.
- **Required vs. Optional Inputs:** Required: Shop name, Email/Google, Password, Currency. Optional: Owner name, Phone, Business type.
- **Existing vs. Missing Automation:** Existing: Google Sign-In, tenant + admin auto-provisioning. Missing: Auto-detect `vi` + `VND` from locale/language; skip redundant fields already entered at registration; starter "Add first product" / "Record first sale" guided launch with persisted dismissal.
- **Error & Recovery:** Inline field validation exists on Web auth; Mobile uses snackbar/form validators. Mobile lacks Forgot Password.
- **Proposed Simplified Workflow (Current → Simplified):**
  - *Current:* Register (English, VND) → Mandatory 3-step modal (re-asks shop name, resets to USD) → Empty dashboard with 6 AI banners.
  - *Simplified:* Register in user's chosen language (`vi` default → `VND` auto-selected, Google 1-tap or email) → Single-screen quick setup (only asks Business Type + optional Shop Phone & VietQR bank info, never re-asks shop name or overwrites VND) → Clean Home with 2 clear starter buttons: **"Thêm mặt hàng đầu tiên"** and **"Bán đơn đầu tiên"**.
- **Platform Design:** Web: Centered notebook card with language toggle working on `/login` & `/register`. Mobile: Single-scroll keyboard-safe setup with numeric keypad for phone.
- **Cross-Platform Acceptance Criteria:** Choosing Vietnamese sets `vi` + `VND` end-to-end on Web & Mobile without ever resetting to `USD`; onboarding never re-asks fields already submitted during registration.

---

### Workflow 2: Product Management
- **User Objective:** Add products quickly with name, unit (`kg`, `thùng`, `cái`), selling price, and optional cost/stock, and find them fast during busy hours.
- **Current Web Sequence:** Sidebar `Products` (`ProductsPage.tsx`) → `+ Add Product` dialog → Name, Unit (plain text `"item"`), Selling Price, optional SKU, Cost, Opening Stock, Min Stock, Photo, Notes, `Track inventory` checkbox → Save.
- **Current Mobile Sequence:** `More` → `Products` (`products_screen.dart`) → `+` → Bottom sheet `_ProductForm` → Name, Unit (`"item"`), Sale Price, optional SKU, Cost, Track Inventory, Opening Stock, Low Stock At, Gallery-only Photo, Notes → Save.
- **Divergences & Friction:**
  - Web shows live gross margin % and CSV export; Mobile hides product photos on list cards and fails to render saved server URLs (`products_screen.dart:350-367`).
  - Web shows red `"Hết hàng"` on `trackInventory: false` services (`ProductsPage.tsx:492-495`).
  - Both lack product **categories** (e.g., *Tôm*, *Cá*, *Mực*, *Đồ khô*), **unit presets**, and **formatted VND inputs** (typing `250000` has no dot separator; Mobile prefills `"250000.0"`).
  - Web has dead `"Select all on this page"` button with no checkboxes (`ProductsPage.tsx:443`).
- **Technical Knowledge Assumed:** `"SKU"`, `"Track inventory"` (vs. *"Theo dõi tồn kho"*), `"Định mức tối thiểu"`, decimal `.0` formatting.
- **Proposed Simplified Workflow (Current → Simplified):**
  - *Current:* 10-field modal with `"item"` unit, raw unformatted VND numbers, no categories, and gallery-only photo on Mobile.
  - *Simplified:* **2-tier form**: *Cơ bản* (visible immediately: Tên hàng, Đơn vị preset chips `Kg / Cái / Hộp / Thùng / Bao`, Giá bán formatted `250.000 ₫`, Tồn kho ban đầu) + *Tùy chọn nâng cao* (collapsed by default: Giá vốn, Báo sắp hết khi dưới, Mã hàng/SKU, Nhóm hàng, Ảnh chụp trực tiếp từ camera, Không theo dõi tồn kho cho dịch vụ).
- **Platform Design:** Web: Table/card view with quick inline search, Low-stock filter pill, and `Ctrl+N` / quick-add drawer. Mobile: Camera + gallery photo picker, fast category/status filter chips, tap card to view quick detail + instant "Kiểm kho" button.
- **Cross-Platform Acceptance Criteria:** Identical required fields, preset Vietnamese units, 0-decimal VND formatting, valid photo rendering on both platforms, and zero false "Out of stock" badges on non-tracked items.

---

### Workflow 3: Inventory & Stock Checks
- **User Objective:** Check what is running low right now and correct physical stock count after weighing/counting without doing mental subtraction.
- **Current Web Sequence:** `ProductsPage` (sees KPI "5 need restock", but **cannot filter** list to those 5) → Click slider icon on a card → `StockAdjustmentModal` (supports `Set actual count` OR `+/-` delta + 7 reason presets) → Save. View history via `History` link (manual adjustments only).
- **Current Mobile Sequence:** `More` → `Products` → Tap product (opens Edit sheet) → Scroll to bottom → Tap `Adjust stock` → Dialog asks **manual `+/-` delta** + free-text reason (`products_screen.dart:403-482`) → Save. `Stock history` shows no dates (`:484-535`).
- **Divergences & Friction:**
  - Mobile forces mental subtraction (`thực tế - hệ thống = ?`) instead of entering actual physical count!
  - Neither Web nor Mobile can filter the product list by `Sắp hết` / `Hết hàng` (even though backend `AttentionFeed` generates `/products?stock=low_stock` links!).
  - Stock history omits sales deductions and purchase receipts, so shopkeepers cannot trace *why* stock changed from 50 kg to 32 kg.
- **Proposed Simplified Workflow (Current → Simplified):**
  - *Current:* Find product → Open edit → Scroll → Compute `actual - system` manually → Type free-text reason → Check fragmented history.
  - *Simplified:* Filter `Sắp hết` / `Hết hàng` in 1 tap → Tap **"Cập nhật tồn thực tế"** directly on product row/card → Default to **"Nhập số tồn thực tế"** (e.g., enter `18 kg`, system displays *"Chênh lệch: -2 kg"* automatically) → Tap 1 of 6 Vietnamese reason chips (*Kiểm kho*, *Hư hỏng/Hao hụt*, *Hết hạn*, *Dùng nội bộ*, *Trả nhà cung cấp*, *Khác*) → Save. Unified stock timeline shows *Bán hàng (-)*, *Nhập hàng (+)*, *Hủy đơn (+)*, and *Kiểm kho (+/-)*.
- **Platform Design:** Web: Bulk stocktake table mode (enter actual counts down a column, save once). Mobile: One-handed quick-count sheet accessible from product card without entering Edit mode.
- **Cross-Platform Acceptance Criteria:** Both platforms default to "Actual count" (`targetQuantity` computed safely server-side), support `stock=low_stock|out_of_stock` filtering, and display unified stock movements with timestamps.

---

### Workflow 4: Recording Sales (Most Frequent Daily Workflow)
- **User Objective:** Record a sale in **under 15 seconds** (for either a walk-in cash customer or a regular wholesale credit customer), adjust negotiated price/weight if needed, mark Paid / Partial / Debt, and hand over or send a receipt.
- **Current Web Sequence:** Sidebar `Sales` (or Dashboard `New sale`) → Opens scrolling `<Dialog>` (`SalesPage.tsx:734-1121`) → Pick Customer from unsearchable `<Select>` (or click `Walk-in Guest`) → Add items via barcode input or unsearchable `<Select>` → Edit qty/price → Pick `Paid in full` / `Partly paid` / `Not paid yet` + Method → Submit → Separately click Receipt icon on list to view/print.
- **Current Mobile Sequence:** Tab `Sales` → `+ New sale` (`SaleFormScreen`, `sales_screen.dart:273-691`) → Pick Customer from unsearchable dropdown (no Walk-in button; defaults to first customer) → Tap `Add item` dialog → Pick product from unsearchable dropdown (no stock shown) → Enter qty (**cannot edit unit price!**) → Save dialog → Scroll down → `Paid now` defaults to **`0`** (must manually type full VND total for cash sales) → Pick English payment method (`Cash`/`Bank transfer`) → Submit.
- **Divergences & Friction:**
  - Mobile blocks negotiated/wholesale pricing (`unitPrice` hardcoded at `sales_screen.dart:441`) and defaults cash sales to unpaid (`Paid now = 0`).
  - Web loses all entered sale lines if user clicks `New customer` inside the modal (`SalesPage.tsx:748-757`).
  - Neither platform supports **inline customer creation**, **discounts**, **change-due calculation** (*Tiền khách đưa → Tiền thối*), **sale date selection**, or **searchable item/customer pickers**.
  - On Mobile, adding the same item twice creates duplicate lines that the backend **rejects** (`BusinessService.cs:235-236`)!
- **Existing vs. Missing Automation:** Existing: Stock deduction, COGS snapshot, initial payment recording, customer debt update, and idempotency all happen atomically on the backend (`BusinessService.cs:230-328`). Missing: Automatic walk-in handling, auto-merge duplicate product lines, auto-fill "Paid in full" default, change-due math, and post-save 1-tap Receipt/Zalo share.
- **Proposed Simplified Workflow (Current → Simplified):**
  - *Current:* Modal/screen with unsearchable dropdowns → fixed price on Mobile → manual full-amount typing → submit → go back to list → find sale → open receipt.
  - *Simplified:*
    1. Tap **"Bán hàng"** → Opens dedicated clean counter workspace (Web: 2-column split screen; Mobile: fast 1-column cart).
    2. **Customer** defaults to **"Khách lẻ"** (1 tap to search/switch to regular customer or `+ Tạo nhanh khách mới` inline without losing cart). If regular customer has existing debt, show subtle amber badge: *"Đang nợ: 4.200.000 ₫"*.
    3. **Add Items** via searchable picker (shows current stock + unit + default price); tapping same item increments quantity; inline editable **Số lượng** (supports decimals like `2,5 kg`) and **Đơn giá** (for wholesale negotiation).
    4. **Payment** defaults to **"Trả đủ"** (`Tiền mặt` / `Chuyển khoản`), with 1-tap switch to **"Trả một phần"** (shows live *"Còn nợ đơn này: X ₫"*) or **"Ghi nợ toàn bộ"** (requires named customer, prompts inline if still "Khách lẻ"). Optional *"Khách đưa → Tiền thối"* helper for cash.
    5. Tap **"Hoàn tất đơn"** → Instant confirmation toast + 1-tap **"Xem / Gửi phiếu"** (Zalo/Print) or **"Bán đơn tiếp"**.
- **Platform Design:** Web: Full-page split workspace (item search/lines left, sticky summary/payment right, keyboard `F2`/`Enter` shortcuts, Hold Order drawer). Mobile: Touch-first cart with bottom sticky total + payment toggle + large `48dp` primary button.
- **Cross-Platform Acceptance Criteria:** Editable unit price, searchable customer/product pickers, default "Paid in full", 1-tap "Khách lẻ" walk-in, auto-merge duplicate lines, inline customer creation, and identical Vietnamese payment labels on both Web and Mobile.

---

### Workflow 5: Customer Management
- **User Objective:** Quickly look up a customer by name or phone, see what they owe at a glance, add a new customer in 5 seconds, or call/message them.
- **Current Web Sequence:** `Customers` (`CustomersPage.tsx`) → Search / Filter (`All`/`With debt`/`Settled`) → Click row to open `CustomerDetailPage` (`/customers/:id`), or click `Collect` / Edit.
- **Current Mobile Sequence:** `More` → `Customers` (`customers_screen.dart`) → Search / Status (`Active`/`Archived`/`All`; no debt filter) → Tapping a customer opens **Edit Contact Form** sheet (`:176`) instead of a customer profile.
- **Divergences & Friction:** Web has a detail page and debt filter (though `?debt=has_debt` deep link is broken at `CustomersPage.tsx:62` and page-only receivables KPI misleads at `:160`); Mobile has no customer detail screen and no debt filter. Neither platform offers tap-to-call on Mobile or inline quick-add from Sales.
- **Proposed Simplified Workflow:**
  - *Simplified:* Both Web and Mobile open a **Customer Hub** on tap/click showing: (1) Big clear **"Còn nợ: X ₫"** (or *"Không còn nợ"*), (2) 3 instant actions: **"Thu nợ"**, **"Bán hàng cho khách này"**, **"Nhắc nợ (Zalo/Gọi)"**, (3) Chronological history of sales & payments, and (4) Secondary `Sửa thông tin` button. Default list filter includes **"Đang nợ"** chip sorted by highest balance.
- **Cross-Platform Acceptance Criteria:** Same Customer Hub structure, server-backed `hasBalance=true` filter & total receivables KPI, and 2-field quick creation (`Tên` + optional `SĐT`).

---

### Workflow 6: Customer Debt Tracking
- **User Objective:** Answer *"Ai đang nợ tôi bao nhiêu và từ bao giờ?"* (Who owes me how much and since when?) in 2 seconds, and send a clear, polite breakdown via Zalo.
- **Current Web Sequence:** Dashboard (`Customers owe you` card → broken `?debt=has_debt` link) → `CustomersPage` → Click `With debt` → Open customer → Click `Statement` (`CustomerStatementModal`, accounting terms `Phát sinh Nợ (+)`, no date filter, hardcoded `"Tenvora Store"`) or `Remind` (`DebtReminderModal`, Zalo/SMS/Copy).
- **Current Mobile Sequence:** Dashboard shows total debt only (non-tappable; `unpaidCustomers` ignored) → `More` → `Customers` → Visually scan list for red numbers (no debt filter) → Tap customer → Scroll past edit fields → Tap `View statement` (`CustomerStatementScreen`, cramped 3-col grid, no Pay button, no share/Zalo).
- **Divergences & Friction:** Mobile cannot filter debtors, cannot send a debt reminder, and cannot share statements. Neither platform shows **overdue aging** (e.g., *Nợ quá 7 ngày / 30 ngày*) or supports invoice due dates.
- **Proposed Simplified Workflow:**
  - *Simplified:* Tapping **"Khách đang nợ"** on Home opens Customers pre-filtered to `Đang nợ`, sorted by oldest/largest debt, with a subtle tag (*"Nợ từ 12/11"*). Opening any customer lets the owner tap **"Gửi đối chiếu công nợ"** (generates a clean plain-Vietnamese summary: *Nợ cũ + Đơn mua chịu - Đã trả = Còn nợ*, with actual shop name and 1-tap Share to Zalo/Copy/Print) or **"Thu nợ ngay"**.
- **Cross-Platform Acceptance Criteria:** Tappable Home debt KPI, working `hasBalance=true` filter, real shop name on all statements/reminders, plain Vietnamese labels (`Mua chịu`, `Đã trả`, `Còn nợ`), and shareable debt summary on both Web & Mobile.

---

### Workflow 7: Recording Payments (Customer Debt Collection & Supplier Payments)
- **User Objective:** When a customer hands over cash or transfers 5.000.000 ₫ against their total debt (or pays a specific bill), record it in 2 taps and immediately see the updated balance.
- **Current Web Sequence:**
  - *Customer:* `CustomersPage` row `Collect` (or `CustomerDetailPage` → `Pay on Account` or per-sale `Pay`) → Enter amount, method, optional ref/notes → Auto-allocates FIFO (exposes `"FIFO"` acronym).
  - *Supplier:* **Broken on `SuppliersPage`** (no Pay button); must use Command Palette or Dashboard → `SupplierPaymentModal` (invalidates wrong cache key `["business-suppliers"]`); per-purchase `Pay` on `PurchasesPage` lacks payment method selector (`:614-661`).
- **Current Mobile Sequence:**
  - *Customer:* Per-sale on `SaleDetailScreen` OR buried inside `_CustomerForm` edit sheet (`customers_screen.dart:518-547`). No notes/reference/date fields.
  - *Supplier:* Per-purchase on `PurchaseDetailScreen` only (no account-level supplier payment on `SuppliersScreen`).
- **Divergences & Friction:** Supplier account payment is broken on Web and missing on Mobile; lump-sum payments cannot be reversed in one click (must reverse each allocated child payment individually); overpayments/deposits are blocked (`AccountPaymentAllocator.cs:283-284`); payment date cannot be backdated (e.g., recording yesterday's bank transfer).
- **Proposed Simplified Workflow:**
  - *Simplified:*
    1. Tap **"Thu nợ"** (on Customer Hub or debtor row) or **"Trả nợ NCC"** (on Supplier Hub or row).
    2. Amount defaults to full balance (editable with formatted VND input + quick chips `Trả hết`, `Một phần`).
    3. Payment method (`Tiền mặt` / `Chuyển khoản` / `Thẻ`), optional Date (defaults to Today), optional Note/Mã giao dịch.
    4. Plain-Vietnamese explanation: *"Hệ thống tự động trừ vào các đơn nợ cũ nhất trước"* (plus optional *"Chọn đơn cụ thể"* toggle when backend manual allocation is added).
    5. Save → Immediately refreshes balance everywhere + offers **"Gửi xác nhận đã thu"**.
- **Cross-Platform Acceptance Criteria:** Both Customer and Supplier account payments work identically on Web and Mobile, immediately update all list/dashboard caches, include payment method + optional date/note, and use zero `"FIFO"` jargon.

---

### Workflow 8: Purchasing & Replenishment
- **User Objective:** Record incoming stock from a supplier (with optional photo of the handwritten wholesale bill), automatically increase inventory and update cost, and track how much is still owed to the supplier.
- **Current Web Sequence:** `Purchases` → `+ New Purchase` modal → Select Supplier → Add lines (optionally link product to update stock & cost) → Enter raw `paymentAmount` (defaults to 0, no Paid/Partial/Unpaid toggle) + Method + optional image upload → Save. (`dueDate` and `scanInvoiceOpen` exist in state but have no UI!)
- **Current Mobile Sequence:** `More` → `Purchases` → `+` (`PurchaseFormScreen`) → Unsearchable Supplier dropdown → Add Item bottom sheet → `Paid now` (default 0) + Method + `ReceiptPhoto` (camera + gallery) → Save.
- **Divergences & Friction:** `SuppliersPage` has no detail/statement view on either platform (`GET /api/suppliers/{id}/statement` is missing in backend!). Web English dropdown says `"owes:"` for supplier payables (inverted meaning, `PurchasesPage.tsx:429`). Mobile `PurchaseDetailScreen` omits the `Paid` / `Outstanding` summary card. Neither platform lets users start a purchase directly from the "Low stock" list.
- **Proposed Simplified Workflow:**
  - *Simplified:* Unified Purchase screen mirroring Sales simplicity: Pick/quick-create Supplier → Add items (searchable product picker or free-text) with Quantity & Giá nhập → 3-way payment toggle (**`Trả đủ` / `Trả một phần` / `Ghi nợ NCC`**) → Optional invoice photo (camera on Mobile, upload/AI scan on Web) → Save (auto-increments stock + updates supplier debt). Add **"Nhập thêm hàng sắp hết"** shortcut from Low Stock filter.
- **Cross-Platform Acceptance Criteria:** Same 3-way payment toggle, supplier detail/statement view on both Web and Mobile, camera/upload bill photo, and accurate payable labels (*"Mình còn nợ NCC"*).

---

### Workflow 9: Invoice/Receipt Handling & Transaction Corrections
- **User Objective:** Print or share a clean receipt via Zalo, and fix an honest mistake (wrong weight, wrong price, customer returned 1 item, or wrong payment method) without breaking the books.
- **Current Web Sequence:**
  - *Receipt:* Click Receipt icon → `ReceiptModal` (prints via raw `window.print()`, copies text, shows **hardcoded fake VietQR `MB-0901234567`**, English `paymentStatus`, and `"Tenvora Store"` from `CustomerDetailPage`).
  - *Corrections:* **No Edit and no Partial Return.** Must click `Void` (`VoidDocumentModal` — irreversible, restores stock, optionally reverses payments) and manually re-enter the entire sale/purchase from scratch. Payment reversal requires reason and exposes `"append-only"`.
- **Current Mobile Sequence:**
  - *Receipt:* **Missing completely** (cannot view, print, or share a receipt).
  - *Corrections:* `SaleDetailScreen`/`PurchaseDetailScreen` → `Void` (hardcodes `reversePayments: true` and `reason: 'Voided from mobile'` — no reason input!). Payment reversal asks for reason.
- **Divergences & Friction:**
  - For a busy shopkeeper, making a typo on 1 of 8 items and being forced to void the whole bill and re-type all 8 items is a deal-breaker.
  - Hardcoded fake VietQR bank account on Web is a critical financial hazard.
- **Proposed Simplified Workflow:**
  - *Receipt:* Clean thermal/A5 receipt & Zalo-ready text/image card on **both** Web and Mobile, using the merchant's real Shop Name, Phone, Address, and **configured** VietQR bank info (hidden if unconfigured).
  - *Corrections (Safe & Auditable):* On any posted sale/purchase, offer **"Sửa / Điều chỉnh đơn"** (backend-atomic Void-and-Replace preserving audit link `ReplacedBySaleId` / `ReplacesSaleId`, pre-filling all lines so the user only fixes the 1 wrong number!) and **"Hủy đơn"** (with clear plain-Vietnamese explanation: *"Tồn kho sẽ được hoàn lại và công nợ sẽ tự động trừ"* + optional reason).
- **Cross-Platform Acceptance Criteria:** Zero hardcoded bank accounts; receipt view + Zalo share on both Web and Mobile; atomic "Correct/Amend" flow pre-filling existing lines; consistent void confirmation with reason input on both platforms.

---

### Workflow 10: Cost/Profit & Business Overview / Reporting
- **User Objective:** At the end of the day or month, answer 4 simple questions in 5 seconds: *Hôm nay bán được bao nhiêu? Thu về bao nhiêu tiền? Lãi khoảng bao nhiêu? Ai đang nợ mình và mình đang nợ ai?*
- **Current Web Sequence:** `BusinessHome` (`Today`/`Week`/`Month`/`All Time`; 4 KPIs with **contradictory Net Profit subtitle** `Sales - (Expenses + Purchases)`; collapsed recent activity) + `ReportsPage` (`This Month`/`Last Month`/`Quarter`/`Year`/`All Time`; no `Today`/`Week`; no custom date range; CSV/HTML/Print PDF export; English accounting terms in parentheses).
- **Current Mobile Sequence:** `DashboardScreen` (`Today`/`Week`/`Month`; 4 non-tappable KPIs; `Sales` mislabeled as `"Bán hàng"` instead of `"Doanh thu"`; `Cash movement` mixes accrued `Purchases` with cash `Supplier payments`) + `ReportsScreen` (`Week`/`Month`/`Year`; no `Today`; no pull-to-refresh; **zero export**).
- **Divergences & Friction:** Period presets don't match between Home and Reports or between Web and Mobile; Net Profit formula is explained inconsistently; `"Tiền mặt thực thu"` mislabels all payment methods (cash + bank transfer + card).
- **Proposed Simplified Workflow:**
  - *Simplified:* Home screen answers the 4 daily questions immediately with **tappable** cards (`Doanh thu`, `Tiền đã thu`, `Lãi ước tính = Doanh thu - Giá vốn - Chi phí`, `Khách đang nợ`, `Mình nợ NCC`), plus an immediately visible **"Cần xử lý hôm nay"** section (top debtors, low stock) and 3 primary action buttons (`Bán hàng`, `Thu nợ`, `Nhập hàng / Chi phí`). Reports supports unified presets (`Hôm nay`, `Tuần này`, `Tháng này`, `Tháng trước`, `Tùy chọn ngày`) with clean export/share on both Web and Mobile.
- **Cross-Platform Acceptance Criteria:** Identical Net Profit definition and Vietnamese labels on Web Home, Web Reports, Mobile Home, and Mobile Reports; tappable drill-downs; separated Cash Flow vs. Accrued Purchases; custom date range support.
