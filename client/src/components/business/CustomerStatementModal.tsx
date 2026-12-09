import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Printer, FileText, ArrowDownRight, ArrowUpRight, X } from "lucide-react";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useLanguage } from "@/contexts/LanguageContext";
import { businessMoney, businessService, CustomerStatement, CustomerStatementEntry } from "@/services/businessService";
import { LoadingState } from "@/components/business/BusinessUI";

interface CustomerStatementModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  customerId: string;
  customerName: string;
  companyName?: string;
}

function escapeHtml(text: string): string {
  return text
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function toIsoDateInput(date: Date): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, "0");
  const d = String(date.getDate()).padStart(2, "0");
  return `${y}-${m}-${d}`;
}

function generateCustomerStatementHtml(params: {
  companyName: string;
  statement: CustomerStatement;
  entries: CustomerStatementEntry[];
  totalDebits: number;
  totalCredits: number;
  closingBalance: number;
  fromDate: string;
  toDate: string;
  isVietnamese: boolean;
}): string {
  const {
    companyName,
    statement,
    entries,
    totalDebits,
    totalCredits,
    closingBalance,
    fromDate,
    toDate,
    isVietnamese,
  } = params;
  const currency = statement.customer.currency || "VND";
  const locale = isVietnamese ? "vi-VN" : "en-US";
  const money = (val: number) => businessMoney(val, currency);
  const periodLabel =
    fromDate || toDate
      ? `${fromDate || "..."} — ${toDate || "..."}`
      : isVietnamese
      ? "Tất cả thời gian"
      : "All time";

  const rowsHtml =
    entries.length === 0
      ? `<tr><td colspan="7" style="text-align:center;padding:18px;color:#57655d;">${escapeHtml(
          isVietnamese ? "Không có giao dịch trong khoảng thời gian này." : "No transactions in this date range.",
        )}</td></tr>`
      : entries
          .map((entry) => {
            const typeLabel =
              entry.type === "Sale"
                ? isVietnamese
                  ? "Đơn bán hàng"
                  : "Sale"
                : isVietnamese
                ? "Thanh toán"
                : "Payment";
            return `<tr>
              <td>${escapeHtml(new Date(entry.date).toLocaleDateString(locale))}</td>
              <td>${escapeHtml(typeLabel)}</td>
              <td class="mono">${escapeHtml(entry.reference || "")}</td>
              <td>${escapeHtml(entry.description || "")}</td>
              <td class="num">${entry.debit > 0 ? escapeHtml(money(entry.debit)) : "—"}</td>
              <td class="num credit">${entry.credit > 0 ? escapeHtml(money(entry.credit)) : "—"}</td>
              <td class="num bold">${escapeHtml(money(entry.runningBalance))}</td>
            </tr>`;
          })
          .join("");

  return `<!DOCTYPE html>
<html lang="${isVietnamese ? "vi" : "en"}">
<head>
  <meta charset="UTF-8">
  <title>${escapeHtml(companyName)} - ${escapeHtml(statement.customer.name)}</title>
  <style>
    * { box-sizing: border-box; margin: 0; padding: 0; }
    body { font-family: "Be Vietnam Pro", system-ui, -apple-system, sans-serif; color: #1f382b; background: #fbf9f4; padding: 24px; font-size: 13px; line-height: 1.5; }
    .sheet { max-width: 820px; margin: 0 auto; background: #fff; border: 1px solid #e3ded4; border-radius: 12px; padding: 28px; }
    .header { display: flex; justify-content: space-between; gap: 16px; border-bottom: 1px solid #e3ded4; padding-bottom: 16px; margin-bottom: 18px; }
    h1 { font-size: 20px; margin-bottom: 4px; }
    .eyebrow { font-size: 11px; letter-spacing: .08em; text-transform: uppercase; color: #57655d; font-weight: 700; }
    .meta { text-align: right; font-size: 12px; color: #57655d; }
    .kpis { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; margin-bottom: 18px; }
    .kpi { border: 1px solid #e3ded4; border-radius: 10px; padding: 12px; background: #fdfcf9; }
    .kpi-label { font-size: 11px; color: #57655d; font-weight: 600; }
    .kpi-val { font-size: 17px; font-weight: 800; margin-top: 4px; font-variant-numeric: tabular-nums; }
    table { width: 100%; border-collapse: collapse; font-size: 12px; }
    th, td { border-bottom: 1px solid #ece7de; padding: 8px 10px; text-align: left; }
    th { background: #f6f3ec; color: #57655d; font-weight: 700; }
    .num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .credit { color: #15803d; }
    .bold { font-weight: 700; }
    .mono { font-family: ui-monospace, SFMono-Regular, monospace; font-size: 11px; color: #57655d; }
    tfoot td { background: #f6f3ec; font-weight: 800; border-top: 2px solid #d5cfc2; }
    .sigs { display: flex; justify-content: space-between; margin-top: 36px; text-align: center; font-size: 12px; color: #57655d; }
    .sig-box { width: 180px; }
    .sig-line { margin-top: 44px; border-top: 1px dashed #b9b2a4; padding-top: 6px; }
    @media print { body { background: #fff; padding: 0; } .sheet { border: none; padding: 0; } }
  </style>
</head>
<body>
  <div class="sheet">
    <div class="header">
      <div>
        <h1>${escapeHtml(companyName)}</h1>
        <p class="eyebrow">${escapeHtml(isVietnamese ? "SỔ THEO DÕI CÔNG NỢ KHÁCH HÀNG" : "CUSTOMER STATEMENT OF ACCOUNT")}</p>
        <p style="margin-top:10px;"><strong>${escapeHtml(statement.customer.name)}</strong>${statement.customer.phone ? ` · ${escapeHtml(statement.customer.phone)}` : ""}</p>
        ${statement.customer.address ? `<p style="color:#57655d;font-size:12px;">${escapeHtml(statement.customer.address)}</p>` : ""}
      </div>
      <div class="meta">
        <div>${escapeHtml(isVietnamese ? "Kỳ đối soát" : "Period")}: <strong>${escapeHtml(periodLabel)}</strong></div>
        <div>${escapeHtml(isVietnamese ? "Ngày in" : "Date Printed")}: <strong>${escapeHtml(new Date().toLocaleDateString(locale))}</strong></div>
        <div>${escapeHtml(isVietnamese ? "Tiền tệ" : "Currency")}: <strong>${escapeHtml(currency)}</strong></div>
      </div>
    </div>
    <div class="kpis">
      <div class="kpi"><div class="kpi-label">${escapeHtml(isVietnamese ? "Tổng mua (Phát sinh tăng)" : "Total Debits (Sales)")}</div><div class="kpi-val">${escapeHtml(money(totalDebits))}</div></div>
      <div class="kpi"><div class="kpi-label">${escapeHtml(isVietnamese ? "Tổng thanh toán (Đã trả)" : "Total Credits (Paid)")}</div><div class="kpi-val credit">${escapeHtml(money(totalCredits))}</div></div>
      <div class="kpi"><div class="kpi-label">${escapeHtml(isVietnamese ? "Số dư nợ hiện tại" : "Closing Balance Due")}</div><div class="kpi-val">${escapeHtml(money(closingBalance))}</div></div>
    </div>
    <table>
      <thead>
        <tr>
          <th>${escapeHtml(isVietnamese ? "Ngày" : "Date")}</th>
          <th>${escapeHtml(isVietnamese ? "Loại" : "Type")}</th>
          <th>${escapeHtml(isVietnamese ? "Chứng từ" : "Ref")}</th>
          <th>${escapeHtml(isVietnamese ? "Diễn giải" : "Description")}</th>
          <th class="num">${escapeHtml(isVietnamese ? "Phát sinh Nợ (+)" : "Debit (+)")}</th>
          <th class="num">${escapeHtml(isVietnamese ? "Đã trả (-)" : "Credit (-)")}</th>
          <th class="num">${escapeHtml(isVietnamese ? "Số dư nợ" : "Balance")}</th>
        </tr>
      </thead>
      <tbody>${rowsHtml}</tbody>
      <tfoot>
        <tr>
          <td colspan="4" class="num">${escapeHtml(isVietnamese ? "TỔNG CỘNG" : "TOTAL")}</td>
          <td class="num">${escapeHtml(money(totalDebits))}</td>
          <td class="num credit">${escapeHtml(money(totalCredits))}</td>
          <td class="num">${escapeHtml(money(closingBalance))}</td>
        </tr>
      </tfoot>
    </table>
    <div class="sigs">
      <div class="sig-box"><strong>${escapeHtml(isVietnamese ? "Người lập biểu" : "Prepared By")}</strong><div class="sig-line">${escapeHtml(isVietnamese ? "(Ký, họ tên)" : "(Signature)")}</div></div>
      <div class="sig-box"><strong>${escapeHtml(isVietnamese ? "Xác nhận của khách hàng" : "Customer Acknowledgment")}</strong><div class="sig-line">${escapeHtml(isVietnamese ? "(Ký, họ tên)" : "(Signature)")}</div></div>
    </div>
  </div>
</body>
</html>`;
}

function printCustomerStatement(html: string): void {
  const blob = new Blob([html], { type: "text/html;charset=utf-8" });
  const blobUrl = URL.createObjectURL(blob);
  const printWindow = window.open(blobUrl, "_blank");

  if (!printWindow) {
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
      printWindow.focus();
      setTimeout(() => {
        printWindow.print();
        URL.revokeObjectURL(blobUrl);
      }, 300);
    },
    { once: true },
  );
}

export function CustomerStatementModal({
  open,
  onOpenChange,
  customerId,
  customerName,
  companyName = "Tenvora Store",
}: CustomerStatementModalProps) {
  const { isVietnamese, t } = useLanguage();
  const [fromDate, setFromDate] = useState("");
  const [toDate, setToDate] = useState("");

  const { data: statement, isLoading } = useQuery({
    queryKey: ["customer-statement", customerId, fromDate, toDate],
    queryFn: () =>
      businessService.getCustomerStatement(
        customerId,
        fromDate || undefined,
        toDate || undefined,
      ),
    enabled: open && !!customerId,
  });

  const filtered = useMemo(() => {
    if (!statement) {
      return { entries: [], totalDebits: 0, totalCredits: 0, closingBalance: 0 };
    }
    const fromTime = fromDate ? new Date(`${fromDate}T00:00:00`).getTime() : null;
    const toTime = toDate ? new Date(`${toDate}T23:59:59.999`).getTime() : null;
    const hasFilter = fromTime !== null || toTime !== null;
    if (!hasFilter) {
      return {
        entries: statement.entries,
        totalDebits: statement.totalDebits,
        totalCredits: statement.totalCredits,
        closingBalance: statement.closingBalance,
      };
    }

    const entries = statement.entries.filter((entry) => {
      const ts = new Date(entry.date).getTime();
      if (fromTime !== null && ts < fromTime) return false;
      if (toTime !== null && ts > toTime) return false;
      return true;
    });
    const totalDebits = entries.reduce((sum, e) => sum + e.debit, 0);
    const totalCredits = entries.reduce((sum, e) => sum + e.credit, 0);
    const closingBalance =
      entries.length > 0 ? entries[entries.length - 1].runningBalance : statement.openingBalance;
    return { entries, totalDebits, totalCredits, closingBalance };
  }, [statement, fromDate, toDate]);

  const applyPreset = (preset: "30d" | "month") => {
    const now = new Date();
    const start =
      preset === "month"
        ? new Date(now.getFullYear(), now.getMonth(), 1)
        : new Date(now.getFullYear(), now.getMonth(), now.getDate() - 30);
    setFromDate(toIsoDateInput(start));
    setToDate(toIsoDateInput(now));
  };

  const handlePrint = () => {
    if (!statement) return;
    const html = generateCustomerStatementHtml({
      companyName,
      statement,
      entries: filtered.entries,
      totalDebits: filtered.totalDebits,
      totalCredits: filtered.totalCredits,
      closingBalance: filtered.closingBalance,
      fromDate,
      toDate,
      isVietnamese,
    });
    printCustomerStatement(html);
  };

  const currency = statement?.customer.currency ?? "VND";
  const money = (val: number) => businessMoney(val, currency);

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-3xl max-h-[90vh] overflow-y-auto">
        <DialogHeader className="no-print flex flex-row flex-wrap items-center justify-between gap-2 pr-8">
          <DialogTitle className="flex items-center gap-2">
            <FileText className="h-5 w-5 text-primary" />
            <span>{isVietnamese ? "Sổ chi tiết công nợ khách hàng" : "Customer Account Statement"}</span>
          </DialogTitle>
          <DialogDescription className="sr-only">
            {isVietnamese ? `Chi tiết giao dịch và công nợ của khách hàng ${customerName}.` : `Customer transaction and outstanding balance details for ${customerName}.`}
          </DialogDescription>
          <Button size="sm" onClick={handlePrint} disabled={!statement} className="gap-1.5 font-bold">
            <Printer className="h-4 w-4" />
            <span>{isVietnamese ? "In sao kê / Lưu PDF" : "Print / Save PDF"}</span>
          </Button>
        </DialogHeader>

        {/* Date-Range Filter */}
        <div className="no-print rounded-xl border bg-muted/20 p-3 space-y-3">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div className="space-y-1">
              <Label htmlFor="statement-from-date" className="text-xs font-semibold">
                {t("statement.fromDate", isVietnamese ? "Từ ngày" : "From date")}
              </Label>
              <Input
                id="statement-from-date"
                type="date"
                value={fromDate}
                onChange={(e) => setFromDate(e.target.value)}
                className="h-9 bg-background text-xs"
              />
            </div>
            <div className="space-y-1">
              <Label htmlFor="statement-to-date" className="text-xs font-semibold">
                {t("statement.toDate", isVietnamese ? "Đến ngày" : "To date")}
              </Label>
              <Input
                id="statement-to-date"
                type="date"
                value={toDate}
                onChange={(e) => setToDate(e.target.value)}
                className="h-9 bg-background text-xs"
              />
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Button type="button" variant="outline" size="sm" onClick={() => applyPreset("30d")} className="h-7 text-xs">
              {t("statement.last30Days", isVietnamese ? "30 ngày qua" : "Last 30 days")}
            </Button>
            <Button type="button" variant="outline" size="sm" onClick={() => applyPreset("month")} className="h-7 text-xs">
              {t("statement.thisMonth", isVietnamese ? "Tháng này" : "This month")}
            </Button>
            {(fromDate || toDate) && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={() => {
                  setFromDate("");
                  setToDate("");
                }}
                className="h-7 gap-1 text-xs text-muted-foreground"
              >
                <X className="h-3.5 w-3.5" />
                {t("statement.clearFilter", isVietnamese ? "Xoá lọc ngày" : "Clear filter")}
              </Button>
            )}
          </div>
        </div>

        {isLoading ? (
          <LoadingState label={isVietnamese ? "Đang chuẩn bị sao kê..." : "Compiling account statement..."} />
        ) : !statement ? (
          <p className="text-center py-8 text-muted-foreground">
            {isVietnamese ? "Không có dữ liệu sao kê." : "No statement data found."}
          </p>
        ) : (
          <div className="space-y-6 pt-2 font-sans" id="printable-statement">
            {/* Header */}
            <div className="border-b pb-4 flex justify-between items-start flex-wrap gap-4">
              <div>
                <h2 className="text-xl font-bold font-serif">{companyName}</h2>
                <p className="text-xs text-muted-foreground uppercase tracking-wider font-semibold mt-0.5">
                  {isVietnamese ? "SỔ THEO DÕI CÔNG NỢ KHÁCH HÀNG" : "CUSTOMER STATEMENT OF ACCOUNT"}
                </p>
                <div className="mt-3 text-sm space-y-0.5">
                  <div>
                    <span className="text-muted-foreground">{isVietnamese ? "Khách hàng" : "Customer"}: </span>
                    <strong className="text-foreground">{statement.customer.name}</strong>
                  </div>
                  {statement.customer.phone && (
                    <div className="text-xs text-muted-foreground">
                      <span>{isVietnamese ? "Điện thoại" : "Phone"}: </span>
                      <span>{statement.customer.phone}</span>
                    </div>
                  )}
                  {statement.customer.address && (
                    <div className="text-xs text-muted-foreground">
                      <span>{isVietnamese ? "Địa chỉ" : "Address"}: </span>
                      <span>{statement.customer.address}</span>
                    </div>
                  )}
                </div>
              </div>

              <div className="text-right text-xs text-muted-foreground space-y-1">
                <div>
                  {isVietnamese ? "Ngày in" : "Date Printed"}:{" "}
                  <strong className="text-foreground">{new Date().toLocaleDateString(isVietnamese ? "vi-VN" : "en-US")}</strong>
                </div>
                <div>
                  {isVietnamese ? "Đơn vị tiền tệ" : "Currency"}: <strong className="text-foreground">{currency}</strong>
                </div>
              </div>
            </div>

            {/* KPI Summary Cards */}
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <div className="rounded-xl border p-3 bg-muted/20">
                <div className="text-xs text-muted-foreground font-medium">
                  {isVietnamese ? "Tổng mua (Phát sinh tăng)" : "Total Debits (Sales)"}
                </div>
                <div className="text-lg font-bold font-serif text-foreground mt-1 tabular-nums">
                  {money(filtered.totalDebits)}
                </div>
              </div>

              <div className="rounded-xl border p-3 bg-emerald-50/50 dark:bg-emerald-950/20 border-emerald-200 dark:border-emerald-900/40">
                <div className="text-xs text-emerald-700 dark:text-emerald-400 font-medium">
                  {isVietnamese ? "Tổng thanh toán (Đã trả)" : "Total Credits (Paid)"}
                </div>
                <div className="text-lg font-bold font-serif text-emerald-800 dark:text-emerald-300 mt-1 tabular-nums">
                  {money(filtered.totalCredits)}
                </div>
              </div>

              <div className="rounded-xl border p-3 bg-amber-50/50 dark:bg-amber-950/20 border-amber-200 dark:border-amber-900/40">
                <div className="text-xs text-amber-700 dark:text-amber-400 font-medium">
                  {isVietnamese ? "Số dư nợ hiện tại" : "Closing Balance Due"}
                </div>
                <div className="text-lg font-bold font-serif text-amber-800 dark:text-amber-300 mt-1 tabular-nums">
                  {money(filtered.closingBalance)}
                </div>
              </div>
            </div>

            {/* Ledger Table */}
            <div className="rounded-xl border overflow-x-auto">
              <table className="w-full text-left text-xs border-collapse">
                <thead>
                  <tr className="bg-muted/50 border-b">
                    <th className="py-2.5 px-3 font-semibold text-muted-foreground">
                      {isVietnamese ? "Ngày" : "Date"}
                    </th>
                    <th className="py-2.5 px-3 font-semibold text-muted-foreground">
                      {isVietnamese ? "Loại giao dịch" : "Type"}
                    </th>
                    <th className="py-2.5 px-3 font-semibold text-muted-foreground">
                      {isVietnamese ? "Chứng từ" : "Ref"}
                    </th>
                    <th className="py-2.5 px-3 font-semibold text-muted-foreground">
                      {isVietnamese ? "Nội dung diễn giải" : "Description"}
                    </th>
                    <th className="py-2.5 px-3 font-semibold text-muted-foreground text-right">
                      {isVietnamese ? "Phát sinh Nợ (+)" : "Debit (+)"}
                    </th>
                    <th className="py-2.5 px-3 font-semibold text-muted-foreground text-right">
                      {isVietnamese ? "Đã trả (-)" : "Credit (-)"}
                    </th>
                    <th className="py-2.5 px-3 font-semibold text-muted-foreground text-right">
                      {isVietnamese ? "Số dư nợ" : "Balance"}
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y">
                  {filtered.entries.length === 0 ? (
                    <tr>
                      <td colSpan={7} className="py-6 text-center text-muted-foreground">
                        {fromDate || toDate
                          ? (isVietnamese ? "Không có giao dịch trong khoảng thời gian đã chọn." : "No transactions in the selected date range.")
                          : (isVietnamese ? "Chưa có phát sinh giao dịch nào." : "No transactions recorded yet.")}
                      </td>
                    </tr>
                  ) : (
                    filtered.entries.map((entry, idx) => (
                      <tr key={idx} className="hover:bg-muted/20">
                        <td className="py-2 px-3 whitespace-nowrap text-muted-foreground">
                          {new Date(entry.date).toLocaleDateString(isVietnamese ? "vi-VN" : "en-US")}
                        </td>
                        <td className="py-2 px-3 whitespace-nowrap">
                          {entry.type === "Sale" ? (
                            <span className="inline-flex items-center gap-1 text-foreground font-medium">
                              <ArrowDownRight className="h-3 w-3 text-muted-foreground" />
                              {isVietnamese ? "Đơn bán hàng" : "Sale"}
                            </span>
                          ) : (
                            <span className="inline-flex items-center gap-1 text-emerald-700 dark:text-emerald-400 font-medium">
                              <ArrowUpRight className="h-3 w-3 text-emerald-600" />
                              {isVietnamese ? "Thanh toán" : "Payment"}
                            </span>
                          )}
                        </td>
                        <td className="py-2 px-3 font-mono text-[11px] text-muted-foreground">
                          {entry.reference}
                        </td>
                        <td className="py-2 px-3 max-w-[200px] truncate" title={entry.description}>
                          {entry.description}
                        </td>
                        <td className="py-2 px-3 text-right tabular-nums font-medium text-foreground">
                          {entry.debit > 0 ? money(entry.debit) : "—"}
                        </td>
                        <td className="py-2 px-3 text-right tabular-nums font-medium text-emerald-700 dark:text-emerald-400">
                          {entry.credit > 0 ? money(entry.credit) : "—"}
                        </td>
                        <td className="py-2 px-3 text-right tabular-nums font-bold text-foreground">
                          {money(entry.runningBalance)}
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
                <tfoot>
                  <tr className="bg-muted/40 font-bold border-t text-foreground">
                    <td colSpan={4} className="py-2.5 px-3 text-right">
                      {isVietnamese ? "TỔNG CỘNG" : "TOTAL"}
                    </td>
                    <td className="py-2.5 px-3 text-right tabular-nums">
                      {money(filtered.totalDebits)}
                    </td>
                    <td className="py-2.5 px-3 text-right tabular-nums text-emerald-700 dark:text-emerald-400">
                      {money(filtered.totalCredits)}
                    </td>
                    <td className="py-2.5 px-3 text-right tabular-nums text-amber-700 dark:text-amber-400">
                      {money(filtered.closingBalance)}
                    </td>
                  </tr>
                </tfoot>
              </table>
            </div>

            {/* Signature Block */}
            <div className="pt-8 flex justify-between text-center text-xs text-muted-foreground">
              <div className="w-40">
                <p className="font-semibold text-foreground mb-12">
                  {isVietnamese ? "Người lập biểu" : "Prepared By"}
                </p>
                <p className="border-t pt-1 border-dashed">{isVietnamese ? "(Ký, họ tên)" : "(Signature)"}</p>
              </div>
              <div className="w-40">
                <p className="font-semibold text-foreground mb-12">
                  {isVietnamese ? "Xác nhận của khách hàng" : "Customer Acknowledgment"}
                </p>
                <p className="border-t pt-1 border-dashed">{isVietnamese ? "(Ký, họ tên)" : "(Signature)"}</p>
              </div>
            </div>
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
