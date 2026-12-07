# Tenvora Real-User Usability Validation Plan (Vietnamese Small-Business Owners)

**Audit ID:** `TEN-PRODUCT-UX-01`  
**Status:** Protocol ready for execution (zero fabricated results; all metrics below are target measurement definitions to be populated during real sessions).

---

## 1. Validation Objective & Philosophy

Verify whether ordinary, non-technical Vietnamese small-business owners—who currently run their shops using **handwritten notebooks, Zalo, and pocket calculators**—can complete daily selling, stock, debt, and correction tasks in Tenvora **without coaching or accounting jargon**.

**Rule:** Validate **twice**:
1. **Milestone 1 (Post-P0 + P1 Core Flow — after `TEN-UX-001` through `TEN-UX-007`):** Test on real Android phones and a laptop/desktop before investing in P2/P3 polish.
2. **Milestone 2 (Post-P2 Parity & Copy Unification — after `TEN-UX-012`):** Re-test with fresh participants to confirm navigation, supplier flows, and Vietnamese copy improvements.

---

## 2. Target Participant Profile (5–7 Participants per Milestone)

Recruit **5 to 7 real small-business owners or family-shop cashiers** in Vietnam (mix of age 25–58, non-IT background):
- **2× Fresh-goods / seafood / produce wholesalers** (frequent decimal weights like `2,5 kg`, negotiated prices per customer, daily credit/debt tabs, Zalo communication).
- **2× Traditional retail / grocery / market stall owners** (fast walk-in cash sales, occasional credit for regulars, quick stock checks).
- **1–3× Small family service/distribution shop owners** (mix of counter Web laptop + owner Android phone).

**Screening Rules:**
- Must currently use paper notebooks, Excel, or basic Zalo notes (not professional accountants).
- At least 3 participants test primarily on **Mobile (Android)** and 2–3 on **Web (laptop/desktop)** so both surfaces are observed under realistic conditions.
- Provide a clean pre-seeded demo shop (realistic Vietnamese items like *Tôm sú loại 1 — 320.000 ₫/kg*, *Cá thu cắt khúc — 240.000 ₫/kg*, *Nước mắm 500ml — 45.000 ₫/chai*, and 3 realistic regular customers with open debt) PLUS a fresh account for Task 0/1.

---

## 3. Session Structure (35–45 Minutes per Participant)

1. **Warm-up (5 min):** Ask how they currently record sales, track who owes them money, and check what is left in stock. Never explain Tenvora's menus beforehand.
2. **Think-Aloud Task Execution (25–30 min):** Read each realistic scenario aloud in natural Vietnamese. Do **not** guide, point at buttons, or explain terms unless the user is completely stuck for >90 seconds (log any intervention as a **Help Request**).
3. **Debrief & Vocabulary Check (5–10 min):** Ask which screens felt natural, which Vietnamese words were confusing, what felt slower than their paper notebook, and rate overall confidence (1–5).

---

## 4. Core Validation Scenarios (6 Mandatory Tasks)

| Task ID | Scenario Prompt (Read Aloud in Natural Vietnamese) | Target Workflow | Success Criteria (Unassisted) |
|---|---|---|---|
| **T1 — Register Product** | *"Cửa hàng mới nhập thêm **Mực ống tươi**, bán theo **kg**, giá **280.000 đ/kg**, hiện trong kho có **15 kg**. Anh/chị thêm mặt hàng này vào sổ giúp em."* | Product Management | Product created with name, unit `kg`, price `280.000 ₫` (exact, not `280 đ`), stock `15`, without confusion over SKU/optional fields. |
| **T2 — Record Sale (Cash + Negotiated Price & Credit)** | **Part A (Walk-in Cash):** *"Khách vãng lai mua **2,5 kg Mực ống tươi**, hôm nay bớt giá còn **270.000 đ/kg**, trả đủ tiền mặt. Anh/chị ghi đơn giúp em."*<br>**Part B (Regular Credit):** *"Chị Lan (khách quen) lấy **3 kg Tôm sú**, trả trước **500.000 đ** chuyển khoản, phần còn lại ghi nợ."* | Recording Sales | Part A recorded as paid walk-in with edited unit price `270.000` and decimal qty `2,5`. Part B recorded under Chị Lan with `500.000` paid and remainder automatically added to debt. |
| **T3 — Check & Update Stock** | *"Cuối ngày cân lại thấy **Mực ống tươi** trong tủ chỉ còn **11 kg** (hao hụt 1,5 kg). Anh/chị kiểm tra xem sổ đang báo còn bao nhiêu và chỉnh lại đúng **11 kg**."* | Inventory & Stock Checks | User finds current stock (`12,5 kg`), updates actual count to `11 kg` without doing manual subtraction error, and selects a reason. |
| **T4 — Find Customer Debt** | *"Anh/chị xem giúp em hiện tại có **những ai đang nợ tiền cửa hàng**, và riêng **Chị Lan** đang nợ tổng cộng bao nhiêu?"* | Customer Debt Tracking | User navigates to debtor list, identifies all customers with open balances, and reads Chị Lan's exact updated balance. |
| **T5 — Record Customer Payment** | *"Chị Lan vừa chuyển khoản trả **1.000.000 đ** tiền nợ. Anh/chị ghi nhận giúp em và kiểm tra lại xem chị còn nợ bao nhiêu."* | Recording Payments | Payment of `1.000.000 ₫` (`Chuyển khoản`) recorded against Chị Lan; user verifies her balance dropped by `1.000.000 ₫` immediately. |
| **T6 — Correct a Mistaken Transaction** | *"Ôi, đơn bán lúc nãy cho khách vãng lai (2,5 kg Mực ống) mình gõ nhầm — thực ra khách chỉ mua **2 kg** thôi. Anh/chị sửa lại đơn đó giúp em."* | Invoice & Transaction Corrections | User locates the sale, corrects quantity from `2,5` to `2` (or voids & replaces cleanly), and verifies total + stock updated accurately without panic. |

---

## 5. Measurement Sheet (Zero Fabricated Data — Populate During Sessions)

Record the following objective observations for every participant × task:

| Metric | How to Measure | Pass Threshold (Target for Milestone 1) |
|---|---|---|
| **Task Completion** | `Pass` (unassisted) / `Pass with Help` / `Fail` (gave up or wrong financial result) | ≥ 80% unassisted `Pass` on T1–T5; ≥ 70% on T6 |
| **Time on Task** | Stopwatch from end of prompt to task confirmation | T2 (Sale) ≤ 45s on first try (≤ 20s on repeat); T4 (Find debt) ≤ 15s; T5 (Collect payment) ≤ 25s |
| **Error Count** | Wrong VND zeroes, wrong customer, accidentally left `Paid = 0`, wrong sign on stock delta, accidental navigation loss | **0 silent financial errors** (e.g., 1000× amount bug or unintended debt) |
| **Help Requests** | Number of times participant asks *"Bấm vào đâu?"* or *"Cái này là gì?"* | ≤ 1 help request across all 6 tasks per participant |
| **Misunderstood Terms** | Exact Vietnamese/English word participant pauses on or misinterprets (log verbatim) | 0 accounting/tech terms (`FIFO`, `append-only`, `SKU`, `Voided`) blocking completion |
| **Hesitation Points** | Screen/widget where participant pauses >5 seconds or taps a non-tappable element (e.g., KPI card) | Logged with screenshot/timestamp for immediate P1/P2 triage |
| **Confidence Score** | Post-session 1–5 rating: *"Nếu ngày mai dùng thay sổ giấy, anh/chị tự tin mức nào?"* | Median ≥ 4.0 / 5.0 |

---

## 6. Triage & Decision Rules After Milestone 1

- **Blocker (Fix Immediately Before Broad Rollout):** Any silent financial mistake (wrong VND amount, accidental debt instead of cash, wrong stock sign) or ≥ 2 participants failing the same core task (T1–T6).
- **Friction (Prioritize in Next Sprint):** Any task taking >2× target time, or ≥ 2 participants misinterpreting the same Vietnamese label or tapping a non-interactive card.
- **Validation Output Artifact:** Summarize real observed scores (never estimates) in `docs/product-audit/VALIDATION_RESULTS_M1.md` after sessions complete, linking every observed friction point back to a Roadmap Task ID (`TEN-UX-xxx`).
