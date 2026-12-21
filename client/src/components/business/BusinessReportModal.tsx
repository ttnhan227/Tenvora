import { useState, useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  Calendar,
  Download,
  FileSpreadsheet,
  FileText,
  Printer,
  ReceiptText,
  TrendingUp,
  WalletCards,
  ArrowDownToLine,
  ChevronDown,
  Loader2,
} from "lucide-react";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogFooter } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/contexts/AuthContext";
import { useLanguage } from "@/contexts/LanguageContext";
import { resolveLocaleTag } from "@/lib/formatting";
import { businessMoney, businessService } from "@/services/businessService";
import {
  BusinessReportData,
  downloadHtmlReport,
  exportReportCsv,
  printReport,
} from "@/lib/reportGenerator";
import { cn } from "@/lib/utils";
import { toast } from "sonner";

interface BusinessReportModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  defaultPeriod?: "month" | "last_month" | "quarter" | "year" | "all";
}

type ReportPeriodKey = "month" | "last_month" | "quarter" | "year" | "all";

export function BusinessReportModal({
  open,
  onOpenChange,
  defaultPeriod = "month",
}: BusinessReportModalProps) {
  const { user } = useAuth();
  const { language, t } = useLanguage();
  const [selectedPeriod, setSelectedPeriod] = useState<ReportPeriodKey>(defaultPeriod);
  const [activeTab, setActiveTab] = useState<"summary" | "sales" | "expenses" | "debts">("summary");

  // Calculate Date Boundaries
  const dateRange = useMemo(() => {
    const now = new Date();
    const year = now.getFullYear();
    const month = now.getMonth(); // 0-indexed
    const localeCode = resolveLocaleTag(language);

    if (selectedPeriod === "month") {
      const from = new Date(Date.UTC(year, month, 1));
      const to = new Date(Date.UTC(year, month + 1, 0, 23, 59, 59));
      const label = t("reports.monthLabel", {
        month: now.toLocaleString(localeCode, { month: "long" }),
        monthNum: (month + 1).toString().padStart(2, "0"),
        year,
      });
      const rangeLabel = `${from.toLocaleDateString(localeCode)} – ${to.toLocaleDateString(localeCode)}`;
      return {
        from: from.toISOString(),
        to: to.toISOString(),
        backendPeriod: "month",
        label,
        rangeLabel,
      };
    }

    if (selectedPeriod === "last_month") {
      const lastMonthYear = month === 0 ? year - 1 : year;
      const lastMonth = month === 0 ? 11 : month - 1;
      const from = new Date(Date.UTC(lastMonthYear, lastMonth, 1));
      const to = new Date(Date.UTC(lastMonthYear, lastMonth + 1, 0, 23, 59, 59));
      const label = t("reports.lastMonthLabel", {
        month: new Date(lastMonthYear, lastMonth, 1).toLocaleString(localeCode, { month: "long" }),
        monthNum: (lastMonth + 1).toString().padStart(2, "0"),
        year: lastMonthYear,
      });
      const rangeLabel = `${from.toLocaleDateString(localeCode)} – ${to.toLocaleDateString(localeCode)}`;
      return {
        from: from.toISOString(),
        to: to.toISOString(),
        backendPeriod: "custom",
        label,
        rangeLabel,
      };
    }

    if (selectedPeriod === "quarter") {
      const q = Math.floor(month / 3);
      const from = new Date(Date.UTC(year, q * 3, 1));
      const to = new Date(Date.UTC(year, (q + 1) * 3, 0, 23, 59, 59));
      const label = t("reports.quarterLabel", { quarter: q + 1, year });
      const rangeLabel = `${from.toLocaleDateString(localeCode)} – ${to.toLocaleDateString(localeCode)}`;
      return {
        from: from.toISOString(),
        to: to.toISOString(),
        backendPeriod: "custom",
        label,
        rangeLabel,
      };
    }

    if (selectedPeriod === "year") {
      const from = new Date(Date.UTC(year, 0, 1));
      const to = new Date(Date.UTC(year, 11, 31, 23, 59, 59));
      const label = t("reports.yearLabel", { year });
      const rangeLabel = `${from.toLocaleDateString(localeCode)} – ${to.toLocaleDateString(localeCode)}`;
      return {
        from: from.toISOString(),
        to: to.toISOString(),
        backendPeriod: "year",
        label,
        rangeLabel,
      };
    }

    // All time
    return {
      from: undefined,
      to: undefined,
      backendPeriod: "all",
      label: t("reports.allTimeOverall"),
      rangeLabel: t("reports.fullBusinessHistory"),
    };
  }, [selectedPeriod, language, t]);

  // Queries
  const dashboardQuery = useQuery({
    queryKey: ["business-report-dashboard", selectedPeriod, dateRange.from, dateRange.to],
    queryFn: () => businessService.getDashboard(dateRange.backendPeriod, dateRange.from, dateRange.to),
    enabled: open,
  });

  const salesQuery = useQuery({
    queryKey: ["business-report-sales", selectedPeriod, dateRange.from, dateRange.to],
    queryFn: () => businessService.getSales("", undefined, dateRange.from, dateRange.to),
    enabled: open,
  });

  const expensesQuery = useQuery({
    queryKey: ["business-report-expenses", selectedPeriod, dateRange.from, dateRange.to],
    queryFn: () => businessService.getBusinessExpenses("", "", dateRange.from, dateRange.to),
    enabled: open,
  });

  const purchasesQuery = useQuery({
    queryKey: ["business-report-purchases", selectedPeriod, dateRange.from, dateRange.to],
    queryFn: () => businessService.getPurchases("", undefined, dateRange.from, dateRange.to),
    enabled: open,
  });

  const isLoading =
    dashboardQuery.isLoading ||
    salesQuery.isLoading ||
    expensesQuery.isLoading ||
    purchasesQuery.isLoading;

  const dash = dashboardQuery.data;
  const currency = dash?.currency ?? user?.preferredCurrency ?? "USD";
  const money = (val: number) => businessMoney(val, currency);

  const salesList = salesQuery.data || [];
  const expensesList = expensesQuery.data || [];
  const purchasesList = purchasesQuery.data || [];

  // Aggregated totals
  const totalSales = dash?.periodSales ?? salesList.reduce((acc, s) => acc + s.totalAmount, 0);
  const totalCollected = dash?.periodPayments ?? salesList.reduce((acc, s) => acc + s.paidAmount, 0);
  const totalExpenses = dash?.periodExpenses ?? expensesList.reduce((acc, e) => acc + e.amount, 0);
  const totalPurchases = dash?.periodPurchases ?? purchasesList.reduce((acc, p) => acc + p.totalAmount, 0);
  const totalSupplierPaid = dash?.periodSupplierPayments ?? purchasesList.reduce((acc, p) => acc + p.paidAmount, 0);
  const netProfit = dash?.periodNetProfit ?? (totalSales - (totalExpenses + totalPurchases));
  const outstandingCustomers = dash?.outstandingCustomers ?? salesList.reduce((acc, s) => acc + s.outstandingBalance, 0);
  const outstandingSuppliers = dash?.outstandingSuppliers ?? purchasesList.reduce((acc, p) => acc + p.outstandingBalance, 0);

  const reportPayload: BusinessReportData = {
    companyName: user?.companyName || t("reports.yourStore"),
    ownerName: user?.fullName || user?.email?.split("@")[0],
    businessType: user?.businessType,
    currency,
    period: selectedPeriod,
    periodLabel: dateRange.label,
    dateRangeLabel: dateRange.rangeLabel,
    language,
    totalSales,
    salesCount: salesList.length,
    totalCollected,
    totalPurchases,
    purchasesCount: purchasesList.length,
    totalSupplierPaid,
    totalExpenses,
    expensesCount: expensesList.length,
    netProfit,
    outstandingCustomers,
    outstandingSuppliers,
    sales: salesList,
    expenses: expensesList,
    purchases: purchasesList,
    unpaidCustomers: dash?.unpaidCustomers || [],
    unpaidSuppliers: dash?.unpaidSuppliers || [],
    recentActivity: dash?.recentActivity || [],
  };

  const handlePrint = () => {
    try {
      printReport(reportPayload);
      toast.success(t("reports.toastPreparingPrint"));
    } catch {
      toast.error(t("reports.toastPrintError"));
    }
  };

  const handleDownloadHtml = () => {
    try {
      downloadHtmlReport(reportPayload);
      toast.success(t("reports.toastDownloadedHtml"));
    } catch {
      toast.error(t("reports.toastDownloadError"));
    }
  };

  const handleExportCsv = () => {
    try {
      exportReportCsv(reportPayload);
      toast.success(t("reports.toastExportedCsv"));
    } catch {
      toast.error(t("reports.toastExportCsvError"));
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-4xl max-h-[90vh] flex flex-col p-0 overflow-hidden">
        {/* Modal Header */}
        <DialogHeader className="p-6 pb-4 border-b bg-card">
          <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
            <div className="flex items-center gap-3">
              <span className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary">
                <FileText className="h-5 w-5" />
              </span>
              <div>
                <DialogTitle className="text-xl font-bold font-serif">
                  {t("reports.modalTitle")}
                </DialogTitle>
                <DialogDescription className="text-xs text-muted-foreground mt-0.5">
                  {user?.companyName || "Tenvora Store"} &bull; {dateRange.label}
                </DialogDescription>
              </div>
            </div>

            {/* Quick Period Picker */}
            <div className="flex items-center gap-1 rounded-xl border bg-muted/40 p-1 self-start sm:self-auto">
              {(
                [
                  { key: "month", label: t("reports.presetMonth") },
                  { key: "last_month", label: t("reports.presetLastMonth") },
                  { key: "quarter", label: t("reports.presetQuarter") },
                  { key: "year", label: t("reports.presetYear") },
                  { key: "all", label: t("reports.presetAll") },
                ] as const
              ).map((p) => (
                <button
                  key={p.key}
                  type="button"
                  onClick={() => setSelectedPeriod(p.key)}
                  className={cn(
                    "rounded-lg px-2.5 py-1 text-xs font-semibold transition-all",
                    selectedPeriod === p.key
                      ? "bg-card text-foreground shadow-sm font-bold"
                      : "text-muted-foreground hover:text-foreground"
                  )}
                >
                  {p.label}
                </button>
              ))}
            </div>
          </div>

          {/* Navigation Sub-Tabs */}
          <div className="flex items-center gap-2 mt-4 pt-3 border-t text-xs font-bold">
            <button
              type="button"
              onClick={() => setActiveTab("summary")}
              className={cn(
                "px-3 py-1.5 rounded-lg transition-colors",
                activeTab === "summary"
                  ? "bg-primary text-primary-foreground font-bold"
                  : "text-muted-foreground hover:bg-muted"
              )}
            >
              {t("reports.tabSummary")}
            </button>
            <button
              type="button"
              onClick={() => setActiveTab("sales")}
              className={cn(
                "px-3 py-1.5 rounded-lg transition-colors",
                activeTab === "sales"
                  ? "bg-primary text-primary-foreground font-bold"
                  : "text-muted-foreground hover:bg-muted"
              )}
            >
              {t("reports.tabSalesCount", { count: salesList.length })}
            </button>
            <button
              type="button"
              onClick={() => setActiveTab("expenses")}
              className={cn(
                "px-3 py-1.5 rounded-lg transition-colors",
                activeTab === "expenses"
                  ? "bg-primary text-primary-foreground font-bold"
                  : "text-muted-foreground hover:bg-muted"
              )}
            >
              {t("reports.tabOutflowCount", { count: expensesList.length + purchasesList.length })}
            </button>
            <button
              type="button"
              onClick={() => setActiveTab("debts")}
              className={cn(
                "px-3 py-1.5 rounded-lg transition-colors",
                activeTab === "debts"
                  ? "bg-primary text-primary-foreground font-bold"
                  : "text-muted-foreground hover:bg-muted"
              )}
            >
              {t("reports.tabDebts")}
            </button>
          </div>
        </DialogHeader>

        {/* Modal Scrollable Body */}
        <div className="flex-1 overflow-y-auto p-6 space-y-6">
          {isLoading ? (
            <div className="flex flex-col items-center justify-center py-20 text-muted-foreground gap-3">
              <Loader2 className="h-7 w-7 animate-spin text-primary" />
              <p className="text-sm font-medium">
                {t("reports.compilingData")}
              </p>
            </div>
          ) : (
            <>
              {/* Top 4 KPI Metrics */}
              <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                <div className="paper-card p-4 bg-card">
                  <div className="flex items-center justify-between text-muted-foreground">
                    <span className="text-xs font-bold uppercase tracking-wider">
                      {t("reports.grossSales")}
                    </span>
                    <ReceiptText className="h-4 w-4 text-primary" />
                  </div>
                  <p className="text-2xl font-bold font-serif mt-2 tabular-nums">{money(totalSales)}</p>
                  <p className="text-xs text-muted-foreground mt-1">
                    {salesList.length} {t("reports.completedCount")}
                  </p>
                </div>

                <div className="paper-card p-4 bg-card">
                  <div className="flex items-center justify-between text-muted-foreground">
                    <span className="text-xs font-bold uppercase tracking-wider">
                      {t("reports.cashInflow")}
                    </span>
                    <ArrowDownToLine className="h-4 w-4 text-emerald-600" />
                  </div>
                  <p className="text-2xl font-bold font-serif mt-2 tabular-nums text-emerald-700 dark:text-emerald-400">
                    {money(totalCollected)}
                  </p>
                  <p className="text-xs text-muted-foreground mt-1">
                    {t("reports.collectedFromClients")}
                  </p>
                </div>

                <div className="paper-card p-4 bg-card">
                  <div className="flex items-center justify-between text-muted-foreground">
                    <span className="text-xs font-bold uppercase tracking-wider">
                      {t("reports.spendAndPurchases")}
                    </span>
                    <WalletCards className="h-4 w-4 text-amber-600" />
                  </div>
                  <p className="text-2xl font-bold font-serif mt-2 tabular-nums">
                    {money(totalExpenses + totalPurchases)}
                  </p>
                  <p className="text-xs text-muted-foreground mt-1">
                    {t("reports.expenses_plus_purchases", {
                      expenses: money(totalExpenses),
                      purchases: money(totalPurchases),
                    })}
                  </p>
                </div>

                <div
                  className={cn(
                    "paper-card p-4 border",
                    netProfit >= 0
                      ? "bg-emerald-500/10 border-emerald-500/30"
                      : "bg-destructive/10 border-destructive/30"
                  )}
                >
                  <div className="flex items-center justify-between">
                    <span className="text-xs font-bold uppercase tracking-wider">
                      {t("reportGen.netOperatingProfit")}
                    </span>
                    <TrendingUp className={cn("h-4 w-4", netProfit >= 0 ? "text-emerald-600" : "text-destructive")} />
                  </div>
                  <p
                    className={cn(
                      "text-2xl font-bold font-serif mt-2 tabular-nums",
                      netProfit >= 0 ? "text-emerald-700 dark:text-emerald-300" : "text-destructive"
                    )}
                  >
                    {money(netProfit)}
                  </p>
                  <p className="text-xs text-muted-foreground mt-1">
                    {t("reports.salesMinusOutflow")}
                  </p>
                </div>
              </div>

              {/* Tab 1: Summary */}
              {activeTab === "summary" && (
                <div className="space-y-4">
                  <div className="paper-card p-5">
                    <h3 className="text-sm font-bold uppercase tracking-wider text-muted-foreground mb-4">
                      {t("reports.cashProfitSummary")}
                    </h3>
                    <div className="divide-y text-sm">
                      <div className="flex justify-between py-2.5">
                        <span className="text-muted-foreground">
                          {t("reports.plusTotalSalesRevenue")}
                        </span>
                        <span className="font-bold tabular-nums">{money(totalSales)}</span>
                      </div>
                      <div className="flex justify-between py-2.5">
                        <span className="text-muted-foreground">
                          {"    • "}{t("reports.bulletCashCollected")}
                        </span>
                        <span className="font-semibold text-emerald-700 dark:text-emerald-400 tabular-nums">
                          {money(totalCollected)}
                        </span>
                      </div>
                      <div className="flex justify-between py-2.5">
                        <span className="text-muted-foreground">
                          {"    • "}{t("reports.bulletClientDebt")}
                        </span>
                        <span className="font-semibold text-amber-700 dark:text-amber-400 tabular-nums">
                          {money(outstandingCustomers)}
                        </span>
                      </div>
                      <div className="flex justify-between py-2.5">
                        <span className="text-muted-foreground">
                          {t("reports.minusOperatingExpenses")}
                        </span>
                        <span className="font-semibold text-destructive tabular-nums">{money(totalExpenses)}</span>
                      </div>
                      <div className="flex justify-between py-2.5">
                        <span className="text-muted-foreground">
                          {t("reports.minusInventoryPurchases")}
                        </span>
                        <span className="font-semibold text-destructive tabular-nums">{money(totalPurchases)}</span>
                      </div>
                      <div className="flex justify-between py-3 font-bold text-base bg-muted/20 px-2 rounded-lg">
                        <span>{t("reports.eqEstimatedNetProfit")}</span>
                        <span
                          className={cn(
                            "tabular-nums font-serif text-lg",
                            netProfit >= 0 ? "text-emerald-700 dark:text-emerald-400" : "text-destructive"
                          )}
                        >
                          {money(netProfit)}
                        </span>
                      </div>
                    </div>
                  </div>

                  {/* Receivables & Payables highlight */}
                  <div className="grid sm:grid-cols-2 gap-4">
                    <div className="paper-card p-4 border-amber-500/20 bg-amber-500/5">
                      <p className="text-xs font-bold text-amber-800 dark:text-amber-300 uppercase">
                        {t("reports.arModalTitle")}
                      </p>
                      <p className="text-xl font-bold font-serif text-amber-800 dark:text-amber-200 mt-1 tabular-nums">
                        {money(outstandingCustomers)}
                      </p>
                      <p className="text-xs text-muted-foreground mt-1">
                        {dash?.unpaidCustomers?.length || 0} {t("reports.arModalCount")}
                      </p>
                    </div>

                    <div className="paper-card p-4 border-border bg-muted/20">
                      <p className="text-xs font-bold text-foreground/80 uppercase">
                        {t("reports.apModalTitle")}
                      </p>
                      <p className="text-xl font-bold font-serif mt-1 tabular-nums">
                        {money(outstandingSuppliers)}
                      </p>
                      <p className="text-xs text-muted-foreground mt-1">
                        {dash?.unpaidSuppliers?.length || 0} {t("reports.apModalCount")}
                      </p>
                    </div>
                  </div>
                </div>
              )}

              {/* Tab 2: Sales Ledger */}
              {activeTab === "sales" && (
                <div className="paper-card overflow-hidden">
                  <div className="border-b p-4 bg-muted/20 flex justify-between items-center">
                    <h3 className="font-bold text-sm">
                      {t("reports.salesTransactions")}
                    </h3>
                    <span className="text-xs text-muted-foreground">
                      {salesList.length} {t("reports.recordsUnit")}
                    </span>
                  </div>
                  {salesList.length === 0 ? (
                    <div className="p-8 text-center text-sm text-muted-foreground">
                      {t("reports.noSalesSelectedPeriod")}
                    </div>
                  ) : (
                    <div className="overflow-x-auto">
                      <table className="w-full text-xs text-left">
                        <thead className="bg-muted/40 text-muted-foreground font-bold border-b">
                          <tr>
                            <th className="py-2.5 px-3">{t("reports.colSaleNo")}</th>
                            <th className="py-2.5 px-3">{t("reportGen.colDate")}</th>
                            <th className="py-2.5 px-3">{t("reportGen.colCustomer")}</th>
                            <th className="py-2.5 px-3 text-right">{t("reportGen.colTotal")}</th>
                            <th className="py-2.5 px-3 text-right">{t("reportGen.csvPaidOut")}</th>
                            <th className="py-2.5 px-3 text-right">{t("reportGen.colBalance")}</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y">
                          {salesList.slice(0, 30).map((s) => (
                            <tr key={s.id} className="hover:bg-muted/30">
                              <td className="py-2 px-3 font-bold">{s.saleNumber}</td>
                              <td className="py-2 px-3 text-muted-foreground">{s.soldAt.slice(0, 10)}</td>
                              <td className="py-2 px-3 font-medium">{s.customerName}</td>
                              <td className="py-2 px-3 text-right font-bold tabular-nums">{money(s.totalAmount)}</td>
                              <td className="py-2 px-3 text-right tabular-nums text-emerald-700 dark:text-emerald-400">
                                {money(s.paidAmount)}
                              </td>
                              <td
                                className={cn(
                                  "py-2 px-3 text-right tabular-nums font-bold",
                                  s.outstandingBalance > 0 && "text-amber-700 dark:text-amber-400"
                                )}
                              >
                                {money(s.outstandingBalance)}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                      {salesList.length > 30 && (
                        <div className="p-2 text-center text-xs text-muted-foreground bg-muted/10 border-t">
                          {t("reports.showingModalLimit", { count: salesList.length })}
                        </div>
                      )}
                    </div>
                  )}
                </div>
              )}

              {/* Tab 3: Expenses & Purchases */}
              {activeTab === "expenses" && (
                <div className="space-y-4">
                  {/* Operating expenses */}
                  <div className="paper-card overflow-hidden">
                    <div className="border-b p-4 bg-muted/20 flex justify-between items-center">
                      <h3 className="font-bold text-sm">
                        {t("reports.operatingExpensesTitle")}
                      </h3>
                      <span className="text-xs font-bold tabular-nums text-destructive">
                        {money(totalExpenses)}
                      </span>
                    </div>
                    {expensesList.length === 0 ? (
                      <div className="p-6 text-center text-sm text-muted-foreground">
                        {t("reports.noExpensesPeriod")}
                      </div>
                    ) : (
                      <div className="overflow-x-auto">
                        <table className="w-full text-xs text-left">
                          <thead className="bg-muted/40 text-muted-foreground font-bold border-b">
                            <tr>
                              <th className="py-2.5 px-3">{t("reportGen.colDate")}</th>
                              <th className="py-2.5 px-3">{t("reportGen.colCategory")}</th>
                              <th className="py-2.5 px-3">{t("reportGen.colDescription")}</th>
                              <th className="py-2.5 px-3 text-right">{t("reportGen.colAmount")}</th>
                            </tr>
                          </thead>
                          <tbody className="divide-y">
                            {expensesList.slice(0, 20).map((e) => (
                              <tr key={e.id} className="hover:bg-muted/30">
                                <td className="py-2 px-3 text-muted-foreground">{e.expenseDate.slice(0, 10)}</td>
                                <td className="py-2 px-3 font-semibold">{e.category}</td>
                                <td className="py-2 px-3 text-muted-foreground">{e.description || "-"}</td>
                                <td className="py-2 px-3 text-right font-bold tabular-nums text-destructive">
                                  {money(e.amount)}
                                </td>
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      </div>
                    )}
                  </div>

                  {/* Inventory purchases */}
                  <div className="paper-card overflow-hidden">
                    <div className="border-b p-4 bg-muted/20 flex justify-between items-center">
                      <h3 className="font-bold text-sm">
                        {t("reports.inventoryPurchasesTitle")}
                      </h3>
                      <span className="text-xs font-bold tabular-nums text-foreground">
                        {money(totalPurchases)}
                      </span>
                    </div>
                    {purchasesList.length === 0 ? (
                      <div className="p-6 text-center text-sm text-muted-foreground">
                        {t("reports.noPurchasesPeriod")}
                      </div>
                    ) : (
                      <div className="overflow-x-auto">
                        <table className="w-full text-xs text-left">
                          <thead className="bg-muted/40 text-muted-foreground font-bold border-b">
                            <tr>
                              <th className="py-2.5 px-3">{t("reportGen.csvBillNo")}</th>
                              <th className="py-2.5 px-3">{t("reportGen.colDate")}</th>
                              <th className="py-2.5 px-3">{t("reportGen.colSupplier")}</th>
                              <th className="py-2.5 px-3 text-right">{t("reportGen.colTotal")}</th>
                              <th className="py-2.5 px-3 text-right">{t("reportGen.colPaid")}</th>
                              <th className="py-2.5 px-3 text-right">{t("reportGen.colBalance")}</th>
                            </tr>
                          </thead>
                          <tbody className="divide-y">
                            {purchasesList.slice(0, 20).map((p) => (
                              <tr key={p.id} className="hover:bg-muted/30">
                                <td className="py-2 px-3 font-bold">{p.purchaseNumber}</td>
                                <td className="py-2 px-3 text-muted-foreground">{p.purchasedAt.slice(0, 10)}</td>
                                <td className="py-2 px-3 font-medium">{p.supplierName}</td>
                                <td className="py-2 px-3 text-right font-bold tabular-nums">{money(p.totalAmount)}</td>
                                <td className="py-2 px-3 text-right tabular-nums">{money(p.paidAmount)}</td>
                                <td className="py-2 px-3 text-right font-bold tabular-nums text-amber-700 dark:text-amber-400">
                                  {money(p.outstandingBalance)}
                                </td>
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      </div>
                    )}
                  </div>
                </div>
              )}

              {/* Tab 4: Debts */}
              {activeTab === "debts" && (
                <div className="space-y-4">
                  <div className="paper-card overflow-hidden">
                    <div className="border-b p-4 bg-amber-500/10 flex justify-between items-center">
                      <h3 className="font-bold text-sm text-amber-900 dark:text-amber-200">
                        {t("reports.customerBalancesTitle")}
                      </h3>
                      <span className="text-xs font-bold text-amber-900 dark:text-amber-200 tabular-nums">
                        {money(outstandingCustomers)}
                      </span>
                    </div>
                    {dash?.unpaidCustomers?.length === 0 ? (
                      <div className="p-6 text-center text-sm text-muted-foreground">
                        {t("reports.noCustomerDebt")}
                      </div>
                    ) : (
                      <div className="divide-y text-xs">
                        {dash?.unpaidCustomers?.map((c) => (
                          <div key={c.id} className="flex items-center justify-between p-3.5 hover:bg-muted/20">
                            <div>
                              <p className="font-bold">{c.name}</p>
                              <p className="text-muted-foreground text-[11px]">{c.phone || c.email || "-"}</p>
                            </div>
                            <div className="text-right">
                              <p className="font-bold text-amber-700 dark:text-amber-400 tabular-nums">
                                {money(c.outstandingBalance)}
                              </p>
                              <p className="text-muted-foreground text-[11px]">
                                {c.salesCount} {t("reports.ordersUnit")}
                              </p>
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>

                  <div className="paper-card overflow-hidden">
                    <div className="border-b p-4 bg-muted/30 flex justify-between items-center">
                      <h3 className="font-bold text-sm">
                        {t("reports.supplierPayablesTitle")}
                      </h3>
                      <span className="text-xs font-bold tabular-nums">{money(outstandingSuppliers)}</span>
                    </div>
                    {dash?.unpaidSuppliers?.length === 0 ? (
                      <div className="p-6 text-center text-sm text-muted-foreground">
                        {t("reports.noSupplierDebts")}
                      </div>
                    ) : (
                      <div className="divide-y text-xs">
                        {dash?.unpaidSuppliers?.map((s) => (
                          <div key={s.id} className="flex items-center justify-between p-3.5 hover:bg-muted/20">
                            <div>
                              <p className="font-bold">{s.name}</p>
                              <p className="text-muted-foreground text-[11px]">{s.phone || "-"}</p>
                            </div>
                            <div className="text-right">
                              <p className="font-bold tabular-nums text-amber-700 dark:text-amber-400">
                                {money(s.outstandingBalance)}
                              </p>
                              <p className="text-muted-foreground text-[11px]">
                                {s.purchaseCount} {t("reports.billsUnit")}
                              </p>
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                </div>
              )}
            </>
          )}
        </div>

        {/* Modal Footer with Actions */}
        <DialogFooter className="p-4 border-t bg-card flex flex-col sm:flex-row items-center justify-between gap-3">
          <div className="text-xs text-muted-foreground hidden sm:block">
            {t("reports.a4FormatNote")}
          </div>

          <div className="flex flex-wrap items-center gap-2 w-full sm:w-auto justify-end">
            <Button
              variant="outline"
              size="sm"
              onClick={handleExportCsv}
              disabled={isLoading}
              className="gap-1.5"
            >
              <FileSpreadsheet className="h-4 w-4 text-emerald-600" />
              <span>{t("reports.exportCsv")}</span>
            </Button>

            <Button
              variant="outline"
              size="sm"
              onClick={handleDownloadHtml}
              disabled={isLoading}
              className="gap-1.5 font-semibold"
            >
              <Download className="h-4 w-4 text-primary" />
              <span>{t("reports.downloadHtml")}</span>
            </Button>

            <Button
              size="sm"
              onClick={handlePrint}
              disabled={isLoading}
              className="gap-1.5 font-bold shadow-sm"
            >
              <Printer className="h-4 w-4" />
              <span>{t("reports.printSavePdf")}</span>
            </Button>
          </div>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
