import { BusinessActivity, BusinessCustomer, BusinessExpense, Purchase, Sale, Supplier, businessMoney } from "@/services/businessService";
import { resolveLocaleTag } from "@/lib/formatting";
import { translate, type SupportedLanguage } from "@/locales";

export interface BusinessReportData {
  companyName: string;
  ownerName?: string;
  businessType?: string;
  phone?: string;
  currency: string;
  period: "today" | "week" | "month" | "last_month" | "quarter" | "year" | "all" | "custom";
  periodLabel: string;
  dateRangeLabel?: string;
  generatedAt?: string;
  language?: SupportedLanguage;
  isVietnamese?: boolean;

  // Executive figures
  totalSales: number;
  salesCount: number;
  totalCollected: number;
  totalPurchases: number;
  purchasesCount: number;
  totalSupplierPaid: number;
  totalExpenses: number;
  expensesCount: number;
  totalCogs?: number;
  grossProfit?: number;
  inventoryValuation?: number;
  netProfit: number;
  outstandingCustomers: number;
  outstandingSuppliers: number;

  // Granular details
  sales?: Sale[];
  expenses?: BusinessExpense[];
  purchases?: Purchase[];
  unpaidCustomers?: BusinessCustomer[];
  unpaidSuppliers?: Supplier[];
  recentActivity?: BusinessActivity[];
}

function resolveReportLanguage(data: Pick<BusinessReportData, "language" | "isVietnamese">): SupportedLanguage {
  if (data.language) return data.language;
  if (data.isVietnamese) return "vi";
  return "en";
}

export function generateBusinessReportHtml(data: BusinessReportData): string {
  const {
    companyName,
    ownerName,
    businessType,
    phone,
    currency,
    periodLabel,
    dateRangeLabel,
    totalSales,
    salesCount,
    totalCollected,
    totalPurchases,
    purchasesCount,
    totalExpenses,
    expensesCount,
    netProfit,
    outstandingCustomers,
    outstandingSuppliers,
    sales = [],
    expenses = [],
    purchases = [],
    unpaidCustomers = [],
    unpaidSuppliers = [],
  } = data;

  const lang = resolveReportLanguage(data);
  const localeTag = resolveLocaleTag(lang);
  const tr = (key: string, params?: Record<string, string | number>) => translate(lang, key, params);

  const genDate = new Date();
  const formattedGenDate = genDate.toLocaleDateString(localeTag, {
    year: "numeric",
    month: "long",
    day: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });

  const money = (val: number) => businessMoney(val, currency);

  // Group expenses by category
  const expenseByCategory: Record<string, number> = {};
  for (const exp of expenses) {
    const cat = exp.category || tr("reportGen.otherExpenses");
    expenseByCategory[cat] = (expenseByCategory[cat] || 0) + exp.amount;
  }
  const expenseCategoryEntries = Object.entries(expenseByCategory).sort((a, b) => b[1] - a[1]);

  const profitMargin = totalSales > 0 ? ((netProfit / totalSales) * 100).toFixed(1) : "0.0";
  const profitColor = netProfit >= 0 ? "#15803d" : "#b91c1c";
  const profitBg = netProfit >= 0 ? "#ecfdf5" : "#fef2f2";

  return `<!DOCTYPE html>
<html lang="${lang}">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>${escapeHtml(tr("reportGen.title"))} - ${escapeHtml(companyName)} (${escapeHtml(periodLabel)})</title>
  <link rel="preconnect" href="https://fonts.googleapis.com">
  <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
  <link href="https://fonts.googleapis.com/css2?family=Be+Vietnam+Pro:wght@400;500;600;700;800&family=Plus+Jakarta+Sans:wght@500;600;700;800&display=swap" rel="stylesheet">
  <style>
    :root {
      --bg: #fbf9f4;
      --paper: #ffffff;
      --card-bg: #fdfcf9;
      --border: #e3ded4;
      --border-light: #ece7de;
      --ink: #1f382b;
      --ink-muted: #57655d;
      --teal: #2f6a55;
      --teal-dark: #224e3e;
      --teal-light: #eaf3ef;
      --amber: #b45309;
      --amber-light: #fef3c7;
      --green: #15803d;
      --green-light: #ecfdf5;
      --red: #b91c1c;
      --red-light: #fef2f2;
    }

    * {
      box-sizing: border-box;
      margin: 0;
      padding: 0;
    }

    body {
      background-color: var(--bg);
      color: var(--ink);
      font-family: "Be Vietnam Pro", "Plus Jakarta Sans", "Segoe UI", -apple-system, BlinkMacSystemFont, "Roboto", sans-serif;
      font-size: 14px;
      line-height: 1.5;
      -webkit-font-smoothing: antialiased;
      padding: 24px;
    }

    .report-container {
      max-width: 960px;
      margin: 0 auto;
      background: var(--paper);
      border: 1px solid var(--border);
      border-radius: 16px;
      box-shadow: 0 4px 20px rgba(31, 56, 43, 0.05);
      overflow: hidden;
    }

    /* Screen Toolbar */
    .screen-toolbar {
      background: var(--teal);
      color: #ffffff;
      padding: 12px 24px;
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 12px;
      border-bottom: 1px solid var(--teal-dark);
    }
    .screen-toolbar .brand-tag {
      font-weight: 700;
      font-size: 13px;
      letter-spacing: 0.05em;
      display: flex;
      align-items: center;
      gap: 8px;
    }
    .screen-toolbar .actions {
      display: flex;
      gap: 8px;
    }
    .btn {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      padding: 7px 14px;
      border-radius: 8px;
      font-size: 13px;
      font-weight: 600;
      cursor: pointer;
      text-decoration: none;
      border: none;
      transition: all 0.15s ease;
    }
    .btn-light {
      background: #ffffff;
      color: var(--teal-dark);
    }
    .btn-light:hover {
      background: #f3f7f5;
    }

    /* Document Header */
    .report-header {
      padding: 32px 36px 24px 36px;
      border-bottom: 2px solid var(--border-light);
      background: linear-gradient(to bottom, #ffffff, var(--card-bg));
    }
    .header-top {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      gap: 20px;
      margin-bottom: 20px;
    }
    .company-title {
      font-family: "Plus Jakarta Sans", "Be Vietnam Pro", sans-serif;
      font-size: 26px;
      font-weight: 700;
      color: var(--teal-dark);
      letter-spacing: -0.015em;
      margin-bottom: 4px;
    }
    .company-badge {
      display: inline-block;
      background: var(--teal-light);
      color: var(--teal);
      font-size: 12px;
      font-weight: 700;
      padding: 2px 10px;
      border-radius: 20px;
      border: 1px solid rgba(47, 106, 85, 0.2);
    }
    .report-meta {
      text-align: right;
      font-size: 13px;
      color: var(--ink-muted);
    }
    .report-meta strong {
      color: var(--ink);
    }

    .report-headline {
      margin-top: 14px;
      padding-top: 16px;
      border-top: 1px dashed var(--border);
      display: flex;
      justify-content: space-between;
      align-items: center;
      flex-wrap: wrap;
      gap: 12px;
    }
    .report-name {
      font-family: Georgia, "Times New Roman", serif;
      font-size: 20px;
      font-weight: 700;
      color: var(--ink);
    }
    .period-badge {
      background: var(--amber-light);
      color: var(--amber);
      font-weight: 700;
      font-size: 13px;
      padding: 4px 12px;
      border-radius: 8px;
      border: 1px solid rgba(180, 83, 9, 0.25);
    }

    /* Main Body */
    .report-body {
      padding: 28px 36px 36px 36px;
    }

    /* KPI Grid */
    .kpi-grid {
      display: grid;
      grid-template-columns: repeat(4, 1fr);
      gap: 14px;
      margin-bottom: 28px;
    }
    .kpi-card {
      background: #ffffff;
      border: 1px solid var(--border);
      border-radius: 12px;
      padding: 16px 18px;
      box-shadow: 0 1px 3px rgba(0,0,0,0.03);
    }
    .kpi-card.highlight {
      background: ${profitBg};
      border-color: rgba(21, 128, 61, 0.25);
    }
    .kpi-label {
      font-size: 12px;
      font-weight: 700;
      color: var(--ink-muted);
      text-transform: uppercase;
      letter-spacing: 0.05em;
      margin-bottom: 6px;
    }
    .kpi-value {
      font-family: "Plus Jakarta Sans", "Be Vietnam Pro", sans-serif;
      font-size: 22px;
      font-weight: 700;
      color: var(--ink);
      font-variant-numeric: tabular-nums;
      margin-bottom: 4px;
    }
    .kpi-value.profit {
      color: ${profitColor};
    }
    .kpi-detail {
      font-size: 12px;
      color: var(--ink-muted);
    }

    .secondary-grid {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 14px;
      margin-bottom: 28px;
    }
    .debt-card {
      background: var(--card-bg);
      border: 1px dashed var(--border);
      border-radius: 12px;
      padding: 14px 18px;
      display: flex;
      justify-content: space-between;
      align-items: center;
    }

    /* Section Styling */
    .section-title {
      font-family: "Plus Jakarta Sans", "Be Vietnam Pro", sans-serif;
      font-size: 17px;
      font-weight: 700;
      color: var(--teal-dark);
      margin: 28px 0 12px 0;
      padding-bottom: 6px;
      border-bottom: 1.5px solid var(--border-light);
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
    .section-title span.count-tag {
      font-family: "Be Vietnam Pro", "Plus Jakarta Sans", sans-serif;
      font-size: 12px;
      font-weight: 600;
      color: var(--ink-muted);
      background: var(--border-light);
      padding: 2px 8px;
      border-radius: 12px;
    }

    /* Tables */
    table.data-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 13px;
      margin-bottom: 20px;
    }
    table.data-table th {
      background: var(--card-bg);
      color: var(--ink-muted);
      font-weight: 700;
      text-align: left;
      padding: 10px 12px;
      border-bottom: 1px solid var(--border);
      font-size: 12px;
      text-transform: uppercase;
      letter-spacing: 0.04em;
    }
    table.data-table td {
      padding: 10px 12px;
      border-bottom: 1px solid var(--border-light);
      vertical-align: middle;
    }
    table.data-table tr:last-child td {
      border-bottom: 1px solid var(--border);
    }
    table.data-table tr:hover {
      background: rgba(245, 243, 238, 0.6);
    }
    .text-right {
      text-align: right !important;
    }
    .text-center {
      text-align: center !important;
    }
    .tabular {
      font-variant-numeric: tabular-nums;
      font-feature-settings: "tnum" 1;
    }
    .font-semibold {
      font-weight: 600;
    }
    .font-bold {
      font-weight: 700;
    }

    /* Pill Badges */
    .status-badge {
      display: inline-flex;
      align-items: center;
      gap: 4px;
      padding: 2px 8px;
      border-radius: 12px;
      font-size: 11px;
      font-weight: 700;
    }
    .status-paid {
      background: var(--green-light);
      color: var(--green);
    }
    .status-partial {
      background: var(--amber-light);
      color: var(--amber);
    }
    .status-unpaid {
      background: var(--red-light);
      color: var(--red);
    }

    /* Expense Category Breakdown */
    .expense-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(200px, 1fr));
      gap: 10px;
      margin-bottom: 20px;
    }
    .expense-cat-card {
      background: var(--card-bg);
      border: 1px solid var(--border-light);
      border-radius: 8px;
      padding: 10px 14px;
    }
    .expense-cat-name {
      font-size: 12px;
      color: var(--ink-muted);
      margin-bottom: 4px;
    }
    .expense-cat-amount {
      font-weight: 700;
      font-size: 15px;
      color: var(--ink);
    }

    /* Signatures */
    .signature-section {
      margin-top: 40px;
      padding-top: 20px;
      border-top: 1px solid var(--border);
      display: flex;
      justify-content: space-between;
      page-break-inside: avoid;
      break-inside: avoid;
    }
    .signature-box {
      text-align: center;
      width: 240px;
    }
    .signature-title {
      font-weight: 700;
      font-size: 13px;
      margin-bottom: 4px;
    }
    .signature-hint {
      font-size: 11px;
      color: var(--ink-muted);
      font-style: italic;
      margin-bottom: 60px;
    }
    .signature-name {
      font-weight: 700;
      font-size: 14px;
      border-top: 1px dotted var(--border);
      padding-top: 6px;
    }

    /* Footer */
    .report-footer {
      padding: 16px 36px;
      background: var(--card-bg);
      border-top: 1px solid var(--border);
      display: flex;
      justify-content: space-between;
      align-items: center;
      font-size: 12px;
      color: var(--ink-muted);
    }

    /* Print Styles */
    @media print {
      body {
        background: #ffffff !important;
        padding: 0 !important;
        font-size: 12px !important;
      }
      .screen-toolbar {
        display: none !important;
      }
      .report-container {
        border: none !important;
        box-shadow: none !important;
        max-width: 100% !important;
        border-radius: 0 !important;
      }
      .report-header {
        padding: 16px 20px 12px 20px !important;
      }
      .report-body {
        padding: 16px 20px !important;
      }
      .kpi-grid {
        gap: 8px !important;
        margin-bottom: 18px !important;
      }
      .kpi-card {
        padding: 10px 12px !important;
      }
      .kpi-value {
        font-size: 18px !important;
      }
      table.data-table th, table.data-table td {
        padding: 6px 8px !important;
        font-size: 11px !important;
      }
      tr {
        page-break-inside: avoid;
        break-inside: avoid;
      }
      .section-title {
        margin: 18px 0 8px 0 !important;
      }
      @page {
        size: A4;
        margin: 10mm 10mm 10mm 10mm;
      }
      * {
        -webkit-print-color-adjust: exact !important;
        print-color-adjust: exact !important;
      }
    }
  </style>
</head>
<body>
  <div class="report-container">
    <!-- Screen-only toolbar -->
    <div class="screen-toolbar no-print">
      <div class="brand-tag">
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round">
          <path d="M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H20v20H6.5a2.5 2.5 0 0 1-2.5-2.5Z"></path>
          <path d="M6 6h10"></path>
          <path d="M6 10h10"></path>
        </svg>
        TENVORA STORE MANAGER &bull; ${escapeHtml(tr("reportGen.brandTag"))}
      </div>
      <div class="actions">
        <button type="button" id="tenvora-print-btn" class="btn btn-light">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
            <polyline points="6 9 6 2 18 2 18 9"></polyline>
            <path d="M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2"></path>
            <rect x="6" y="14" width="12" height="8"></rect>
          </svg>
          ${escapeHtml(tr("reportGen.printPdf"))}
        </button>
      </div>
    </div>

    <!-- Document Header -->
    <header class="report-header">
      <div class="header-top">
        <div>
          <h1 class="company-title">${escapeHtml(companyName)}</h1>
          <div style="display: flex; gap: 8px; align-items: center; margin-top: 4px;">
            <span class="company-badge">${escapeHtml(businessType || tr("reportGen.retailStore"))}</span>
            ${ownerName ? `<span style="font-size: 13px; color: var(--ink-muted);">&bull; ${escapeHtml(tr("reportGen.owner"))}: <strong>${escapeHtml(ownerName)}</strong></span>` : ""}
            ${phone ? `<span style="font-size: 13px; color: var(--ink-muted);">&bull; ${escapeHtml(tr("reportGen.phoneShort"))}: ${escapeHtml(phone)}</span>` : ""}
          </div>
        </div>
        <div class="report-meta">
          <div>${escapeHtml(tr("reportGen.generated"))}: <strong>${formattedGenDate}</strong></div>
          <div>${escapeHtml(tr("reportGen.currency"))}: <strong>${currency}</strong></div>
          ${dateRangeLabel ? `<div>${escapeHtml(tr("reportGen.periodRange"))}: <strong>${escapeHtml(dateRangeLabel)}</strong></div>` : ""}
        </div>
      </div>

      <div class="report-headline">
        <div class="report-name">${escapeHtml(tr("reportGen.headline"))}</div>
        <div class="period-badge">${escapeHtml(periodLabel)}</div>
      </div>
    </header>

    <!-- Main Content -->
    <main class="report-body">
      <!-- KPI Executive Grid -->
      <section class="kpi-grid">
        <div class="kpi-card">
          <div class="kpi-label">${escapeHtml(tr("reportGen.grossRevenue"))}</div>
          <div class="kpi-value">${money(totalSales)}</div>
          <div class="kpi-detail">${salesCount} ${escapeHtml(tr("reportGen.salesCompleted"))}</div>
        </div>

        <div class="kpi-card">
          <div class="kpi-label">${escapeHtml(tr("reportGen.cashCollected"))}</div>
          <div class="kpi-value">${money(totalCollected)}</div>
          <div class="kpi-detail">${escapeHtml(tr("reportGen.paymentsReceived"))}</div>
        </div>

        <div class="kpi-card">
          <div class="kpi-label">${escapeHtml(tr("reportGen.outflowSpend"))}</div>
          <div class="kpi-value">${money(totalExpenses + totalPurchases)}</div>
          <div class="kpi-detail">${money(totalExpenses)} ${escapeHtml(tr("reportGen.expShort"))} + ${money(totalPurchases)} ${escapeHtml(tr("reportGen.purchShort"))}</div>
        </div>

        <div class="kpi-card highlight">
          <div class="kpi-label">${escapeHtml(tr("reportGen.netOperatingProfit"))}</div>
          <div class="kpi-value profit">${money(netProfit)}</div>
          <div class="kpi-detail">${escapeHtml(tr("reportGen.margin"))}: ~${profitMargin}%</div>
        </div>
      </section>

      <!-- Receivables & Payables Summary -->
      <section class="secondary-grid">
        <div class="debt-card">
          <div>
            <div style="font-size: 12px; font-weight: 700; color: var(--amber); text-transform: uppercase;">
              ${escapeHtml(tr("reportGen.receivablesTitle"))}
            </div>
            <div style="font-size: 12px; color: var(--ink-muted); margin-top: 2px;">
              ${unpaidCustomers.length} ${escapeHtml(tr("reportGen.customersWithBalances"))}
            </div>
          </div>
          <div style="font-family: 'Plus Jakarta Sans', 'Be Vietnam Pro', sans-serif; font-size: 20px; font-weight: 700; color: var(--amber);" class="tabular">
            ${money(outstandingCustomers)}
          </div>
        </div>

        <div class="debt-card">
          <div>
            <div style="font-size: 12px; font-weight: 700; color: var(--ink); text-transform: uppercase;">
              ${escapeHtml(tr("reportGen.payablesTitle"))}
            </div>
            <div style="font-size: 12px; color: var(--ink-muted); margin-top: 2px;">
              ${unpaidSuppliers.length} ${escapeHtml(tr("reportGen.suppliersWithBalances"))}
            </div>
          </div>
          <div style="font-family: 'Plus Jakarta Sans', 'Be Vietnam Pro', sans-serif; font-size: 20px; font-weight: 700; color: var(--ink);" class="tabular">
            ${money(outstandingSuppliers)}
          </div>
        </div>
      </section>

      <!-- Section: Expense Breakdown by Category -->
      ${expenseCategoryEntries.length > 0 ? `
      <section>
        <h2 class="section-title">
          ${escapeHtml(tr("reportGen.secExpenses"))}
          <span class="count-tag">${expenseCategoryEntries.length} ${escapeHtml(tr("reportGen.categoriesUnit"))}</span>
        </h2>
        <div class="expense-grid">
          ${expenseCategoryEntries.map(([cat, amt]) => `
            <div class="expense-cat-card">
              <div class="expense-cat-name">${escapeHtml(cat)}</div>
              <div class="expense-cat-amount tabular">${money(amt)}</div>
            </div>
          `).join("")}
        </div>
        ${expenses.length > 0 ? `
          <table class="data-table" style="margin-top: 12px;">
            <thead>
              <tr>
                <th style="width: 14%;">${escapeHtml(tr("reportGen.colDate"))}</th>
                <th style="width: 20%;">${escapeHtml(tr("reportGen.colCategory"))}</th>
                <th>${escapeHtml(tr("reportGen.colDescription"))}</th>
                <th class="text-right" style="width: 18%;">${escapeHtml(tr("reportGen.colAmount"))}</th>
              </tr>
            </thead>
            <tbody>
              ${expenses.map(e => `
                <tr>
                  <td>${e.expenseDate.slice(0, 10)}</td>
                  <td class="font-semibold">${escapeHtml(e.category)}</td>
                  <td>${escapeHtml(e.description || "-")}</td>
                  <td class="text-right tabular font-bold" style="color: var(--red);">${money(e.amount)}</td>
                </tr>
              `).join("")}
            </tbody>
          </table>
        ` : ""}
      </section>
      ` : ""}

      <!-- Section: Sales Invoices -->
      <section>
        <h2 class="section-title">
          ${escapeHtml(tr("reportGen.secSales"))}
          <span class="count-tag">${sales.length} ${escapeHtml(tr("reportGen.salesUnit"))}</span>
        </h2>
        ${sales.length === 0 ? `
          <p style="color: var(--ink-muted); font-style: italic; margin-bottom: 20px;">
            ${escapeHtml(tr("reportGen.noSalesPeriod"))}
          </p>
        ` : `
          <table class="data-table">
            <thead>
              <tr>
                <th style="width: 14%;">${escapeHtml(tr("reportGen.colInvoice"))}</th>
                <th style="width: 14%;">${escapeHtml(tr("reportGen.colSaleDate"))}</th>
                <th>${escapeHtml(tr("reportGen.colCustomer"))}</th>
                <th class="text-right" style="width: 16%;">${escapeHtml(tr("reportGen.colTotal"))}</th>
                <th class="text-right" style="width: 16%;">${escapeHtml(tr("reportGen.colCollected"))}</th>
                <th class="text-right" style="width: 16%;">${escapeHtml(tr("reportGen.colBalance"))}</th>
                <th class="text-center" style="width: 12%;">${escapeHtml(tr("reportGen.colStatus"))}</th>
              </tr>
            </thead>
            <tbody>
              ${sales.map(s => {
                const statusClass = s.paymentStatus === "Paid" ? "status-paid" : s.paymentStatus === "Partially paid" ? "status-partial" : "status-unpaid";
                const statusText = s.paymentStatus === "Paid"
                  ? tr("receipt.statusPaid")
                  : s.paymentStatus === "Partially paid"
                  ? tr("receipt.statusPartial")
                  : tr("receipt.statusUnpaid");
                const d = new Date(s.soldAt).toLocaleDateString(localeTag, { year: "numeric", month: "2-digit", day: "2-digit" });
                return `
                <tr>
                  <td class="font-bold">${escapeHtml(s.saleNumber)}</td>
                  <td>${d}</td>
                  <td>${escapeHtml(s.customerName || "-")}</td>
                  <td class="text-right tabular font-semibold">${money(s.totalAmount)}</td>
                  <td class="text-right tabular">${money(s.paidAmount)}</td>
                  <td class="text-right tabular font-bold" style="${s.outstandingBalance > 0 ? "color: var(--amber);" : ""}">${money(s.outstandingBalance)}</td>
                  <td class="text-center"><span class="status-badge ${statusClass}">${escapeHtml(statusText)}</span></td>
                </tr>
                `;
              }).join("")}
            </tbody>
            <tfoot>
              <tr style="background: var(--card-bg); font-weight: 700;">
                <td colspan="3">${escapeHtml(tr("reportGen.totalUpper"))}</td>
                <td class="text-right tabular font-bold">${money(totalSales)}</td>
                <td class="text-right tabular font-bold">${money(totalCollected)}</td>
                <td class="text-right tabular font-bold" style="color: var(--amber);">${money(outstandingCustomers)}</td>
                <td></td>
              </tr>
            </tfoot>
          </table>
        `}
      </section>

      <!-- Section: Purchases -->
      ${purchases.length > 0 ? `
      <section>
        <h2 class="section-title">
          ${escapeHtml(tr("reportGen.secPurchases"))}
          <span class="count-tag">${purchases.length} ${escapeHtml(tr("reportGen.billsUnit"))}</span>
        </h2>
        <table class="data-table">
          <thead>
            <tr>
              <th style="width: 14%;">${escapeHtml(tr("reportGen.colPurchaseNo"))}</th>
              <th style="width: 14%;">${escapeHtml(tr("reportGen.colPurchaseDate"))}</th>
              <th>${escapeHtml(tr("reportGen.colSupplier"))}</th>
              <th class="text-right" style="width: 16%;">${escapeHtml(tr("reportGen.colTotal"))}</th>
              <th class="text-right" style="width: 16%;">${escapeHtml(tr("reportGen.colPaid"))}</th>
              <th class="text-right" style="width: 16%;">${escapeHtml(tr("reportGen.colBalance"))}</th>
            </tr>
          </thead>
          <tbody>
            ${purchases.map(p => {
              const d = new Date(p.purchasedAt).toLocaleDateString(localeTag, { year: "numeric", month: "2-digit", day: "2-digit" });
              return `
              <tr>
                <td class="font-bold">${escapeHtml(p.purchaseNumber)}</td>
                <td>${d}</td>
                <td>${escapeHtml(p.supplierName || "-")}</td>
                <td class="text-right tabular font-semibold">${money(p.totalAmount)}</td>
                <td class="text-right tabular">${money(p.paidAmount)}</td>
                <td class="text-right tabular font-bold" style="${p.outstandingBalance > 0 ? "color: var(--amber);" : ""}">${money(p.outstandingBalance)}</td>
              </tr>
              `;
            }).join("")}
          </tbody>
          <tfoot>
            <tr style="background: var(--card-bg); font-weight: 700;">
              <td colspan="3">${escapeHtml(tr("reportGen.totalPurchasesUpper"))}</td>
              <td class="text-right tabular font-bold">${money(totalPurchases)}</td>
              <td class="text-right tabular font-bold">${money(purchases.reduce((acc, p) => acc + p.paidAmount, 0))}</td>
              <td class="text-right tabular font-bold" style="color: var(--amber);">${money(outstandingSuppliers)}</td>
            </tr>
          </tfoot>
        </table>
      </section>
      ` : ""}

      <!-- Section: Unpaid Customers Follow-up -->
      ${unpaidCustomers.length > 0 ? `
      <section>
        <h2 class="section-title">
          ${escapeHtml(tr("reportGen.secUnpaidCustomers"))}
          <span class="count-tag">${unpaidCustomers.length} ${escapeHtml(tr("reportGen.debtorsUnit"))}</span>
        </h2>
        <table class="data-table">
          <thead>
            <tr>
              <th>${escapeHtml(tr("reportGen.colCustomerName"))}</th>
              <th style="width: 25%;">${escapeHtml(tr("reportGen.colPhone"))}</th>
              <th class="text-center" style="width: 15%;">${escapeHtml(tr("reportGen.colSalesCount"))}</th>
              <th class="text-right" style="width: 25%;">${escapeHtml(tr("reportGen.colOutstandingBalance"))}</th>
            </tr>
          </thead>
          <tbody>
            ${unpaidCustomers.map(c => `
              <tr>
                <td class="font-bold">${escapeHtml(c.name)}</td>
                <td>${escapeHtml(c.phone || "-")}</td>
                <td class="text-center">${c.salesCount}</td>
                <td class="text-right tabular font-bold" style="color: var(--amber);">${money(c.outstandingBalance)}</td>
              </tr>
            `).join("")}
          </tbody>
        </table>
      </section>
      ` : ""}

      <!-- Accounting Signatures -->
      <section class="signature-section">
        <div class="signature-box">
          <div class="signature-title">${escapeHtml(tr("reportGen.preparedBy"))}</div>
          <div class="signature-hint">(${escapeHtml(tr("reportGen.signatureHint"))})</div>
          <div class="signature-name">${escapeHtml(ownerName || "Tenvora Admin")}</div>
        </div>

        <div class="signature-box">
          <div class="signature-title">${escapeHtml(tr("reportGen.authorizedOwner"))}</div>
          <div class="signature-hint">(${escapeHtml(tr("reportGen.signatureHint"))})</div>
          <div class="signature-name">${escapeHtml(companyName)}</div>
        </div>
      </section>
    </main>

    <!-- Document Footer -->
    <footer class="report-footer">
      <div>${escapeHtml(tr("reportGen.footerBrand"))}</div>
      <div>${tr("reportGen.footerConfidential")}</div>
    </footer>
  </div>
</body>
</html>`;
}

function escapeHtml(str: string): string {
  if (!str) return "";
  return str
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#039;");
}

export function downloadHtmlReport(data: BusinessReportData, filename?: string): void {
  const html = generateBusinessReportHtml(data);
  const blob = new Blob([html], { type: "text/html;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  
  const cleanName = data.companyName.toLowerCase().replace(/[^a-z0-9]/gi, "_").slice(0, 25);
  const periodSlug = data.periodLabel.toLowerCase().replace(/[^a-z0-9]/gi, "_");
  const defaultFilename = `Tenvora_Report_${cleanName}_${periodSlug}.html`;

  link.setAttribute("href", url);
  link.setAttribute("download", filename || defaultFilename);
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  URL.revokeObjectURL(url);
}

export function printReport(data: BusinessReportData): void {
  const html = generateBusinessReportHtml(data);
  const blob = new Blob([html], { type: "text/html;charset=utf-8" });
  const blobUrl = URL.createObjectURL(blob);

  const wirePrintControls = (win: Window | null) => {
    if (!win) return;
    try {
      const btn = win.document?.getElementById("tenvora-print-btn");
      btn?.addEventListener("click", () => win.print());
    } catch {
      // Cross-origin or closed window; ignore
    }
  };

  const printWindow = window.open(blobUrl, "_blank");
  if (!printWindow) {
    // Fallback using invisible iframe loaded from same-origin Blob URL (no document.write)
    const iframe = document.createElement("iframe");
    iframe.style.position = "fixed";
    iframe.style.right = "0";
    iframe.style.bottom = "0";
    iframe.style.width = "0";
    iframe.style.height = "0";
    iframe.style.border = "0";
    iframe.addEventListener(
      "load",
      () => {
        wirePrintControls(iframe.contentWindow);
        iframe.contentWindow?.focus();
        setTimeout(() => {
          iframe.contentWindow?.print();
          setTimeout(() => {
            iframe.remove();
            URL.revokeObjectURL(blobUrl);
          }, 2000);
        }, 300);
      },
      { once: true },
    );
    iframe.src = blobUrl;
    document.body.appendChild(iframe);
    return;
  }

  printWindow.opener = null;
  printWindow.addEventListener(
    "load",
    () => {
      wirePrintControls(printWindow);
      printWindow.focus();
      setTimeout(() => {
        printWindow.print();
        URL.revokeObjectURL(blobUrl);
      }, 300);
    },
    { once: true },
  );
}

export function buildReportCsv(data: BusinessReportData): string {
  const { currency, sales = [], expenses = [], purchases = [] } = data;
  const lang = resolveReportLanguage(data);
  const localeTag = resolveLocaleTag(lang);
  const tr = (key: string) => translate(lang, key);

  const lines: string[] = [
    `"${tr("reportGen.titleUpper")}"`,
    `"${tr("reportGen.csvStore")}","${data.companyName.replace(/"/g, '""')}"`,
    `"${tr("reportGen.csvPeriod")}","${data.periodLabel.replace(/"/g, '""')}"`,
    `"${tr("reportGen.generatedDate")}","${new Date().toLocaleDateString(localeTag)}"`,
    `"${tr("reportGen.currency")}","${currency}"`,
    "",
    `"=== ${tr("reportGen.csvFinancialSummary")} ==="`,
    `"${tr("reportGen.csvMetric")}","${tr("reportGen.csvValue")}"`,
    `"${tr("reportGen.csvGrossRevenue")}","${data.totalSales}"`,
    `"${tr("reportGen.cashCollected")}","${data.totalCollected}"`,
    `"${tr("reportGen.csvOperatingExpenses")}","${data.totalExpenses}"`,
    `"${tr("reportGen.csvInventoryPurchases")}","${data.totalPurchases}"`,
    `"${tr("reportGen.csvGrossProfit")}","${data.grossProfit ?? (data.totalSales - (data.totalCogs ?? 0))}"`,
    `"${tr("reportGen.csvInventoryValuation")}","${data.inventoryValuation ?? 0}"`,
    `"${tr("reportGen.netOperatingProfit")}","${data.netProfit}"`,
    `"${tr("reportGen.csvAccountsReceivable")}","${data.outstandingCustomers}"`,
    `"${tr("reportGen.csvAccountsPayable")}","${data.outstandingSuppliers}"`,
    "",
    `"=== ${tr("reportGen.csvSalesLedger")} ==="`,
    `"${tr("reportGen.colInvoice")}","${tr("reportGen.colDate")}","${tr("reportGen.colCustomer")}","${tr("reportGen.colTotal")}","${tr("reportGen.csvPaidOut")}","${tr("reportGen.colBalance")}","${tr("reportGen.colStatus")}"`,
    ...sales.map(s => `"${s.saleNumber}","${s.soldAt.slice(0, 10)}","${(s.customerName || "").replace(/"/g, '""')}","${s.totalAmount}","${s.paidAmount}","${s.outstandingBalance}","${s.paymentStatus}"`),
    "",
    `"=== ${tr("reportGen.csvOperatingExpensesHeader")} ==="`,
    `"${tr("reportGen.colDate")}","${tr("reportGen.colCategory")}","${tr("reportGen.colDescription")}","${tr("reportGen.colAmount")}"`,
    ...expenses.map(e => `"${e.expenseDate.slice(0, 10)}","${(e.category || "").replace(/"/g, '""')}","${(e.description || "").replace(/"/g, '""')}","${e.amount}"`),
    "",
    `"=== ${tr("reportGen.csvInventoryPurchasesHeader")} ==="`,
    `"${tr("reportGen.csvBillNo")}","${tr("reportGen.colDate")}","${tr("reportGen.colSupplier")}","${tr("reportGen.colTotal")}","${tr("reportGen.colPaid")}","${tr("reportGen.colBalance")}"`,
    ...purchases.map(p => `"${p.purchaseNumber}","${p.purchasedAt.slice(0, 10)}","${(p.supplierName || "").replace(/"/g, '""')}","${p.totalAmount}","${p.paidAmount}","${p.outstandingBalance}"`),
  ];

  return lines.join("\r\n");
}

export function exportReportCsv(data: BusinessReportData, filename?: string): void {
  // Prepend UTF-8 BOM
  const csvContent = "\uFEFF" + buildReportCsv(data);
  const blob = new Blob([csvContent], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");

  const cleanName = data.companyName.toLowerCase().replace(/[^a-z0-9]/gi, "_").slice(0, 25);
  const periodSlug = data.periodLabel.toLowerCase().replace(/[^a-z0-9]/gi, "_");
  const defaultFilename = `Tenvora_Report_${cleanName}_${periodSlug}.csv`;

  link.setAttribute("href", url);
  link.setAttribute("download", filename || defaultFilename);
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  URL.revokeObjectURL(url);
}
