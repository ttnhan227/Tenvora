# Tenvora Product, GUI, Copy & Cross-Platform Design Principles

**Audit ID:** `TEN-PRODUCT-UX-01`  
**Status:** Enforceable product standards for all future Web (`client/`), Mobile (`mobile/`), and Backend (`server/`) work on Tenvora.

---

## 1. Product Philosophy: *Simple Outside. Sophisticated Inside.*

1. **Design Around Shopkeeper Tasks, Not Database Tables.**
   - Every primary screen must answer a concrete daily question (*Bán hàng*, *Thu nợ*, *Kiểm kho*, *Hôm nay lời bao nhiêu?*).
   - Never force users to visit two screens to complete one mental task (e.g., creating a customer before recording a cash sale, or voiding and re-typing 8 items to fix 1 quantity).
2. **Absorb Financial Complexity Inside the Backend.**
   - Stock updates, COGS snapshots, FIFO debt allocation, idempotency retries, tenant locking, and audit trails happen automatically on the server.
   - Never expose software/database/accounting internals (`FIFO`, `append-only`, `Voided`, `documentRef`, `Idempotency-Key`, `Phát sinh Nợ`) in user-facing copy.
3. **Preserve Tenvora's Warm Business-Notebook Identity (`AGENTS.md`).**
   - Keep paper-toned surfaces (`#F7F3E8` / `42 38% 95%`), forest/teal ink (`#316D58` / `158 38% 31%`), and restrained amber/crimson signals.
   - **No generic SaaS dashboard bloat:** Do not add decorative vanity charts, multicolor gradients, or crowded KPI grids. Every number on screen must be actionable (tappable to drill down).
4. **AI Is a Quiet Helper, Never the Main Obstacle.**
   - Core manual workflows (*Bán hàng*, *Thu nợ*, *Nhập hàng*, *Kiểm kho*) must be 100% first-class and faster than typing a chat prompt.
   - Do not pin persistent AI banners (`ContextualAiBar`) above every business screen or give AI a prime mobile bottom-nav slot at the expense of Customers/Debt or Products/Stock.

---

## 2. GUI, Interaction & Form Simplicity Standards

1. **Progressive Disclosure (2-Tier Forms).**
   - Show only the **3–4 essential fields** needed to complete a task immediately; tuck secondary/optional fields (`SKU`, `Email`, `Address`, `Min Stock`, `Notes`) under a clean *"Tùy chọn thêm"* toggle.
2. **Smart Defaults That Match Real Trade.**
   - **Language & Currency:** Selecting Vietnamese automatically defaults workspace currency to `VND` and never resets it to `USD`.
   - **New Sale:** Defaults to `Khách lẻ` (walk-in) and `Trả đủ` (Paid in full, `Tiền mặt`). Switching to `Ghi nợ` prompts for a named customer inline.
   - **Stock Check:** Defaults to **"Nhập tồn thực tế"** (actual physical count), never forcing users to compute `+/-` deltas mentally.
   - **Payment:** Defaults to full outstanding balance, editable with 1-tap `Trả hết` / `Trả một phần`.
3. **Zero Unsearchable Dropdowns for Growing Lists.**
   - Customers, Suppliers, and Products must always use **searchable pickers** (supporting name, phone, and SKU) with an inline **`+ Tạo nhanh`** option that never discards the active sale/purchase draft.
4. **Error Prevention & Calm Recovery.**
   - **VND Numeric Entry:** Format amounts with live dot separators (`1.500.000`) and parse both `.` and `,` safely for VND (0 decimals). Never prefill `150000.0`.
   - **Safe Corrections:** Never force users to lose work. Provide **"Sửa đơn"** (atomic void-and-replace with prefilled lines) alongside **"Hủy đơn"** (with plain-Vietnamese explanation of stock & debt effects).
   - **Inline Validation:** Validate on blur/submit with clear inline Vietnamese field messages and focus-first-invalid — never rely only on disappearing toasts.
5. **Accessibility & Physical Ergonomics.**
   - Minimum touch target `44×44 px` on Web and `48×48 dp` on Mobile.
   - Tabular numerals (`font-variant-numeric: tabular-nums`) on all currency and quantity columns.
   - Every status color (amber warning, red debt/error, green paid) must pair with a clear Vietnamese text label and meet WCAG AA 4.5:1 contrast.

---

## 3. Canonical Vietnamese Terminology Glossary (Web + Mobile Single Source of Truth)

All Web (`client/src/locales/vi.ts`) and Mobile (`mobile/lib/core/localization/vi.json`) strings MUST follow this glossary. **Zero inline `isVietnamese ? ... : ...` ternaries in business pages** — all copy must live in the shared localization catalogs.

| Concept (EN) | Canonical Vietnamese (USE THIS) | Forbidden / Deprecated Terms |
|---|---|---|
| Workspace / Shop | **Cửa hàng** | ~~Không gian làm việc~~, ~~Không gian~~ |
| Business Name | **Tên cửa hàng / doanh nghiệp** | ~~Tên doanh nghiệp~~ (alone) |
| Base Currency | **Đơn vị tiền tệ** | ~~Tiền tệ cơ sở~~ |
| Product / Item | **Mặt hàng** (or **Sản phẩm** consistently; pick **Mặt hàng** for retail/wholesale ledger) | Mixing `Hàng hoá` / `Sản phẩm` / `Mặt hàng` on the same screen |
| Default Unit | **Cái** / **Kg** / **Hộp** / **Thùng** (preset chips) | ~~item~~ |
| Low Stock Threshold | **Báo sắp hết khi dưới** | ~~Định mức tối thiểu~~, ~~Cảnh báo khi~~ |
| Sale / Order | **Đơn bán** (receipt: **Phiếu bán hàng**) | Mixing `Giao dịch` / `Đơn hàng` / `Hóa đơn` |
| Walk-in Customer | **Khách lẻ** | ~~Walk-in Guest~~ |
| Purchase | **Đơn nhập** (nav: **Nhập hàng**) | Mixing `Mua hàng` / `Lần nhập` / `Phiếu nhập` |
| Revenue (KPI) | **Doanh thu** | ~~Bán hàng~~ (for KPI metric!) |
| Total Collected (Cash + Transfer + Card) | **Tiền đã thu** | ~~Tiền mặt thực thu~~ |
| Net Profit | **Lãi ước tính** (subtitle: *Doanh thu - Giá vốn - Chi phí*) | Contradictory *Doanh thu - (Chi phí + Nhập hàng)* |
| Customer Owes | **Khách đang nợ** / **Còn nợ** | ~~Phát sinh Nợ (+)~~, ~~Khoản phải thu~~ (in daily UI) |
| You Owe Supplier | **Nợ nhà cung cấp** / **Mình còn nợ** | ~~owes:~~ (inverted) |
| Paid in Full | **Đã thanh toán** (or **Trả đủ** on checkout toggle) | ~~Paid~~, ~~Đã thu / Đã trả~~ |
| Partially Paid | **Trả một phần** | ~~Partially paid~~ |
| Unpaid / On Credit | **Ghi nợ** (status: **Chưa thanh toán**) | ~~Unpaid~~ |
| Collect Debt / Pay Supplier | **Thu nợ** / **Trả nợ NCC** | ~~Pay on Account~~ |
| Auto FIFO Allocation | **Tự động trừ từ đơn cũ nhất** | ~~FIFO~~ |
| Posted Status | **Hoàn tất** | ~~Đã ghi sổ~~ |
| Voided Status | **Đã hủy** | ~~Đã hủy (Voided)~~, ~~Huỷ bỏ~~ |
| Reverse Payment | **Hủy khoản thu** / **Hủy khoản trả** | ~~Đảo khoản thanh toán~~, ~~append-only~~ |
| Audit Log | **Lịch sử thao tác** | ~~Nhật ký kiểm toán~~ |
| Review Queue | **Chờ xác nhận** | ~~Hàng đợi duyệt~~ |
| Unlinked Purchase Item | **Hàng ngoài danh mục** | ~~Mặt hàng không liên kết~~ |
| Tone & Spelling | Consistent modern Vietnamese diacritics: **hủy**, **xóa**, **hóa**, **tùy**. Warm, concise, polite. | Mixing `hủy`/`huỷ`, `hóa`/`hoá`, developer/ERP jargon |

### Formatting Rules (Enforced Across Both Platforms)
- **VND Display:** `125.000 ₫` (dot thousands separator, 0 decimals, trailing `₫`, always bound to app language, never browser OS locale).
- **Dates:** `dd/MM/yyyy` (e.g., `07/12/2026`) and `HH:mm dd/MM/yyyy` in Vietnamese mode.
- **Quantities:** Strip trailing `.0` (`5 kg`, not `5.0 kg`); preserve meaningful decimals (`2,5 kg`).

---

## 4. Cross-Platform Consistency Contract (Web vs. Mobile)

| Layer | Must Be 100% Identical | Platform-Native Adaptation |
|---|---|---|
| **Business Rules & Math** | Stock checks, COGS, Net Profit formula, FIFO allocation, debt balance, VND rounding, RBAC permissions. | None — single backend source of truth. |
| **Core Workflows & Capabilities** | Both platforms must support: editable sale unit price, walk-in sales, Paid/Partial/Debt toggle, physical-count stock check, Customer Hub & Debtor filter, Supplier payment & statement, Receipt view/share, Safe Sale/Purchase correction. | **Web:** Keyboard shortcuts (`Ctrl+K`, `Enter` scan), split-screen sale counter, wide comparison tables, A4/thermal print & CSV export.<br>**Mobile:** 1-handed bottom sheets, camera photo capture for products/bills, tap-to-call & native Zalo/OS share sheet, compact cards with large `48dp` actions. |
| **Navigation Priority** | Top 4 daily jobs (Home, Sales, Customers/Debt, Products/Stock) reachable in **1 tap/click**. | **Web:** Clean left sidebar (Home, Bán hàng, Khách hàng, Mặt hàng, Nhập hàng, Chi phí, Báo cáo; Setup & AI tucked cleanly below).<br>**Mobile:** 4-tab bottom bar: **Trang chủ**, **Bán hàng**, **Khách hàng** (or **Sổ nợ**), **Thêm** (with Products/Stock prominent at top of More & Home Quick Actions; AI Agent accessible via header sparkle button or More). |
| **Cache & Reactivity** | Every mutation immediately refreshes balances, stock, and dashboard totals across all visible views. | **Web:** Centralized `queryKeys.ts` invalidation.<br>**Mobile:** All list/report screens subscribe to `TenvoraRepository.changes` + support `RefreshIndicator`. |
