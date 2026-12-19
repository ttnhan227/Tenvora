import { useMemo, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import {
  ArrowDownRight,
  ArrowLeft,
  ArrowUpRight,
  FileText,
  Mail,
  MapPin,
  Phone,
  Plus,
  Printer,
  Truck,
  WalletCards,
  X,
} from "lucide-react";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, MoneyCard, StatusPill } from "@/components/business/BusinessUI";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { SupplierPaymentModal } from "@/components/business/SupplierPaymentModal";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/contexts/AuthContext";
import { useLanguage } from "@/contexts/LanguageContext";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";
import { formatAppDate, formatAppDateTime } from "@/lib/formatting";
import {
  businessMoney,
  businessService,
  SupplierStatement,
  SupplierStatementEntry,
} from "@/services/businessService";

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

function generateSupplierStatementHtml(params: {
  companyName: string;
  statement: SupplierStatement;
  entries: SupplierStatementEntry[];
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
  const currency = statement.supplier.currency || "VND";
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
      ? `<tr><td colspan="6" style="text-align:center;padding:18px;color:#57655d;">${escapeHtml(
          isVietnamese ? "Không có giao dịch trong khoảng thời gian này." : "No transactions in this date range.",
        )}</td></tr>`
      : entries
          .map((entry) => {
            const typeLabel =
              entry.type === "Purchase"
                ? isVietnamese
                  ? "Đơn nhập hàng"
                  : "Purchase"
                : entry.type === "Payment reversal"
                ? isVietnamese
                  ? "Hoàn tác thanh toán"
                  : "Payment reversal"
                : isVietnamese
                ? "Thanh toán"
                : "Payment";
            return `<tr>
              <td>${escapeHtml(new Date(entry.date).toLocaleDateString(locale))}</td>
              <td>${escapeHtml(typeLabel)}</td>
              <td class="mono">${escapeHtml(entry.reference || "")}</td>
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
  <title>${escapeHtml(companyName)} - ${escapeHtml(statement.supplier.name)}</title>
  <style>
    * { box-sizing: border-box; margin: 0; padding: 0; }
    body { font-family: "Be Vietnam Pro", system-ui, -apple-system, sans-serif; color: #1f382b; background: #fbf9f4; padding: 24px; font-size: 13px; line-height: 1.5; }
    .sheet { max-width: 820px; margin: 0 auto; background: #fff; border: 1px solid #e3ded4; border-radius: 12px; padding: 28px; }
    .header { display: flex; justify-content: space-between; gap: 16px; border-bottom: 1px solid #e3ded4; padding-bottom: 16px; margin-bottom: 18px; }
    h1 { font-size: 20px; margin-bottom: 4px; }
    .eyebrow { font-size: 11px; letter-spacing: .08em; text-transform: uppercase; color: #57655d; font-weight: 700; }
    .meta { text-align: right; font-size: 12px; color: #57655d; }
    .kpis { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; margin-bottom: 18px; }
    .kpi { border: 1px solid #e3ded4; border-radius: 10px; padding: 12px; background: #fbf9f4; }
    .kpi-label { font-size: 11px; color: #57655d; text-transform: uppercase; letter-spacing: .06em; font-weight: 700; }
    .kpi-value { font-size: 16px; font-weight: 800; margin-top: 4px; }
    .kpi-value.credit { color: #047857; }
    .kpi-value.debt { color: #b45309; }
    table { width: 100%; border-collapse: collapse; margin-top: 8px; }
    th, td { padding: 8px 10px; border-bottom: 1px solid #e3ded4; text-align: left; }
    th { font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: #57655d; background: #f6f3ec; }
    .num { text-align: right; font-variant-numeric: tabular-nums; }
    .mono { font-family: ui-monospace, SFMono-Regular, monospace; font-size: 12px; }
    .credit { color: #047857; }
    .bold { font-weight: 700; }
    tfoot td { font-weight: 800; background: #fbf9f4; border-top: 2px solid #d5cfc2; }
    @media print { body { background: #fff; padding: 0; } .sheet { border: none; padding: 12px; } }
  </style>
</head>
<body>
  <div class="sheet">
    <div class="header">
      <div>
        <div class="eyebrow">${escapeHtml(isVietnamese ? "Sao kê công nợ nhà cung cấp" : "Supplier account statement")}</div>
        <h1>${escapeHtml(companyName)}</h1>
        <div>${escapeHtml(statement.supplier.name)}${statement.supplier.phone ? ` · ${escapeHtml(statement.supplier.phone)}` : ""}</div>
      </div>
      <div class="meta">
        <div><strong>${escapeHtml(isVietnamese ? "Kỳ đối soát" : "Period")}:</strong> ${escapeHtml(periodLabel)}</div>
        <div><strong>${escapeHtml(isVietnamese ? "Ngày in" : "Printed")}:</strong> ${escapeHtml(new Date().toLocaleDateString(locale))}</div>
      </div>
    </div>
    <div class="kpis">
      <div class="kpi"><div class="kpi-label">${escapeHtml(isVietnamese ? "Tổng tiền nhập" : "Total purchases")}</div><div class="kpi-value">${escapeHtml(money(totalDebits))}</div></div>
      <div class="kpi"><div class="kpi-label">${escapeHtml(isVietnamese ? "Đã thanh toán" : "Total paid")}</div><div class="kpi-value credit">${escapeHtml(money(totalCredits))}</div></div>
      <div class="kpi"><div class="kpi-label">${escapeHtml(isVietnamese ? "Cửa hàng còn nợ NCC" : "We owe")}</div><div class="kpi-value debt">${escapeHtml(money(closingBalance))}</div></div>
    </div>
    <table>
      <thead>
        <tr>
          <th>${escapeHtml(isVietnamese ? "Ngày" : "Date")}</th>
          <th>${escapeHtml(isVietnamese ? "Loại" : "Type")}</th>
          <th>${escapeHtml(isVietnamese ? "Chứng từ" : "Reference")}</th>
          <th class="num">${escapeHtml(isVietnamese ? "Nhập hàng" : "Purchased")}</th>
          <th class="num">${escapeHtml(isVietnamese ? "Đã trả" : "Paid")}</th>
          <th class="num">${escapeHtml(isVietnamese ? "Còn nợ NCC" : "Balance")}</th>
        </tr>
      </thead>
      <tbody>${rowsHtml}</tbody>
      <tfoot>
        <tr>
          <td colspan="3">${escapeHtml(isVietnamese ? "TỔNG CỘNG" : "TOTAL")}</td>
          <td class="num">${escapeHtml(money(totalDebits))}</td>
          <td class="num credit">${escapeHtml(money(totalCredits))}</td>
          <td class="num">${escapeHtml(money(closingBalance))}</td>
        </tr>
      </tfoot>
    </table>
  </div>
</body>
</html>`;
}

function printSupplierStatement(html: string): void {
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
        iframe.contentWindow?.print();
        setTimeout(() => {
          iframe.remove();
          URL.revokeObjectURL(blobUrl);
        }, 1000);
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
      printWindow.print();
    },
    { once: true },
  );
  setTimeout(() => URL.revokeObjectURL(blobUrl), 60_000);
}

export default function SupplierDetailPage() {
  const { id = "" } = useParams();
  const { user } = useAuth();
  const { isVietnamese, t } = useLanguage();
  const { canManageRecords } = useBusinessPermissions();

  const [payOpen, setPayOpen] = useState(false);
  const [statementOpen, setStatementOpen] = useState(false);
  const [fromDate, setFromDate] = useState("");
  const [toDate, setToDate] = useState("");

  const detailQuery = useQuery({
    queryKey: ["supplier", id],
    queryFn: () => businessService.getSupplier(id),
    enabled: !!id,
  });

  const statementQuery = useQuery({
    queryKey: ["supplier-statement", id, fromDate, toDate],
    queryFn: () => businessService.getSupplierStatement(id, fromDate || undefined, toDate || undefined),
    enabled: statementOpen && !!id,
  });

  const methodLabel = (method: string) =>
    isVietnamese
      ? ({ Cash: "Tiền mặt", "Bank transfer": "Chuyển khoản", Card: "Thẻ", Other: "Khác" }[method] ?? method)
      : method;

  const filteredStatement = useMemo(() => {
    const st = statementQuery.data;
    if (!st) return null;
    const fromTime = fromDate ? new Date(`${fromDate}T00:00:00`).getTime() : null;
    const toTime = toDate ? new Date(`${toDate}T23:59:59.999`).getTime() : null;
    const entries = st.entries.filter((entry) => {
      const ts = new Date(entry.date).getTime();
      if (fromTime !== null && ts < fromTime) return false;
      if (toTime !== null && ts > toTime) return false;
      return true;
    });
    if (!fromDate && !toDate) {
      return {
        entries,
        totalDebits: st.totalDebits,
        totalCredits: st.totalCredits,
        closingBalance: st.closingBalance,
      };
    }
    const totalDebits = entries.reduce((sum, e) => sum + e.debit, 0);
    const totalCredits = entries.reduce((sum, e) => sum + e.credit, 0);
    const closingBalance = entries.length > 0 ? entries[entries.length - 1].runningBalance : st.closingBalance;
    return { entries, totalDebits, totalCredits, closingBalance };
  }, [statementQuery.data, fromDate, toDate]);

  const applyLast30Days = () => {
    const now = new Date();
    const start = new Date(now);
    start.setDate(now.getDate() - 30);
    setFromDate(toIsoDateInput(start));
    setToDate(toIsoDateInput(now));
  };

  const applyThisMonth = () => {
    const now = new Date();
    const start = new Date(now.getFullYear(), now.getMonth(), 1);
    setFromDate(toIsoDateInput(start));
    setToDate(toIsoDateInput(now));
  };

  const supplier = detailQuery.data?.supplier;
  const purchases = detailQuery.data?.purchases ?? [];
  const payments = detailQuery.data?.payments ?? [];

  return (
    <DashboardLayout>
      <div className="space-y-6">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Button variant="ghost" asChild className="gap-2 pl-2">
            <Link to="/suppliers">
              <ArrowLeft className="h-4 w-4" />
              {t("nav.suppliers")}
            </Link>
          </Button>
          {supplier && (
            <div className="flex flex-wrap items-center gap-2">
              <Button variant="outline" onClick={() => setStatementOpen(true)} className="gap-2">
                <FileText className="h-4 w-4" />
                {t("supplier.statement")}
              </Button>
              {canManageRecords && (
                <Button variant="outline" asChild className="gap-2">
                  <Link to={`/purchases?create=1&supplier=${supplier.id}`}>
                    <Plus className="h-4 w-4" />
                    {isVietnamese ? "Nhập hàng" : "New purchase"}
                  </Link>
                </Button>
              )}
              {canManageRecords && supplier.outstandingBalance > 0 && supplier.status !== "Archived" && (
                <Button onClick={() => setPayOpen(true)} className="gap-2">
                  <WalletCards className="h-4 w-4" />
                  {t("supplier.paySupplier")}
                </Button>
              )}
            </div>
          )}
        </div>

        {detailQuery.isLoading ? (
          <LoadingState label={isVietnamese ? "Đang mở hồ sơ nhà cung cấp…" : "Loading supplier details…"} />
        ) : detailQuery.isError ? (
          <QueryErrorState
            error={detailQuery.error}
            retrying={detailQuery.isFetching}
            onRetry={() => {
              void detailQuery.refetch();
            }}
          />
        ) : !supplier ? (
          <EmptyState
            icon={Truck}
            title={isVietnamese ? "Không tìm thấy nhà cung cấp" : "Supplier not found"}
            description={isVietnamese ? "Nhà cung cấp này không tồn tại hoặc đã bị xóa." : "This supplier does not exist."}
          />
        ) : (
          <>
            <section className="paper-card p-6">
              <div className="flex flex-wrap items-start justify-between gap-4">
                <div>
                  <div className="flex flex-wrap items-center gap-2">
                    <h1 className="text-2xl font-bold">{supplier.name}</h1>
                    <StatusPill status={supplier.status} />
                  </div>
                  <div className="mt-3 flex flex-wrap gap-4 text-sm text-muted-foreground">
                    {supplier.phone && (
                      <span className="inline-flex items-center gap-1.5">
                        <Phone className="h-4 w-4" />
                        {supplier.phone}
                      </span>
                    )}
                    {supplier.email && (
                      <span className="inline-flex items-center gap-1.5">
                        <Mail className="h-4 w-4" />
                        {supplier.email}
                      </span>
                    )}
                    {supplier.address && (
                      <span className="inline-flex items-center gap-1.5">
                        <MapPin className="h-4 w-4" />
                        {supplier.address}
                      </span>
                    )}
                  </div>
                  {supplier.notes && (
                    <p className="mt-3 text-sm text-muted-foreground">{supplier.notes}</p>
                  )}
                </div>
              </div>

              <div className="mt-6 grid gap-4 sm:grid-cols-3">
                <MoneyCard
                  label={isVietnamese ? "Tổng tiền đã nhập" : "Total purchased"}
                  value={businessMoney(supplier.totalPurchases, supplier.currency)}
                  detail={isVietnamese ? `${supplier.purchaseCount} đơn nhập hàng` : `${supplier.purchaseCount} purchases`}
                  icon={Truck}
                  tone="plain"
                />
                <MoneyCard
                  label={isVietnamese ? "Đã thanh toán" : "Total paid"}
                  value={businessMoney(supplier.totalPaid, supplier.currency)}
                  detail={isVietnamese ? "Đã thanh toán cho NCC" : "Paid to supplier"}
                  icon={WalletCards}
                  tone="good"
                />
                <MoneyCard
                  label={t("supplier.weOwe")}
                  value={businessMoney(supplier.outstandingBalance, supplier.currency)}
                  detail={
                    supplier.outstandingBalance > 0
                      ? isVietnamese
                        ? "Số dư cửa hàng còn nợ NCC"
                        : "Remaining balance we owe"
                      : isVietnamese
                      ? "Đã thanh toán đủ"
                      : "Settled in full"
                  }
                  icon={FileText}
                  tone={supplier.outstandingBalance > 0 ? "attention" : "plain"}
                />
              </div>
            </section>

            <section className="space-y-3">
              <h2 className="text-lg font-bold">
                {isVietnamese ? `Đơn nhập hàng (${purchases.length})` : `Purchases (${purchases.length})`}
              </h2>
              {purchases.length === 0 ? (
                <EmptyState
                  icon={Truck}
                  title={isVietnamese ? "Chưa có đơn nhập hàng" : "No purchases yet"}
                  description={
                    isVietnamese
                      ? "Các đơn nhập hàng từ nhà cung cấp này sẽ hiển thị tại đây."
                      : "Purchases recorded from this supplier will appear here."
                  }
                />
              ) : (
                <div className="space-y-3">
                  {purchases.map((p) => (
                    <article key={p.id} className="paper-card flex flex-wrap items-center justify-between gap-4 p-4">
                      <div>
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="font-mono text-sm font-bold">{p.purchaseNumber}</span>
                          <StatusPill status={p.status === "Voided" ? "Voided" : p.paymentStatus} />
                        </div>
                        <p className="mt-1 text-sm text-muted-foreground">
                          {p.items.map((i) => `${i.quantity} ${i.unit} ${i.description}`).join(" · ")}
                        </p>
                        <p className="mt-1 text-xs text-muted-foreground">{formatAppDateTime(p.purchasedAt)}</p>
                      </div>
                      <div className="text-right">
                        <p className="text-lg font-bold tabular-nums">{businessMoney(p.totalAmount, p.currency)}</p>
                        <p className="text-xs text-muted-foreground">
                          {isVietnamese ? "Đã trả" : "Paid"}: {businessMoney(p.paidAmount, p.currency)}
                        </p>
                        {p.outstandingBalance > 0 && p.status !== "Voided" && (
                          <p className="text-xs font-semibold text-amber-700 dark:text-amber-300">
                            {t("supplier.weOwe")}: {businessMoney(p.outstandingBalance, p.currency)}
                          </p>
                        )}
                      </div>
                    </article>
                  ))}
                </div>
              )}
            </section>

            {payments.length > 0 && (
              <section className="space-y-3">
                <h2 className="text-lg font-bold">
                  {isVietnamese ? `Lịch sử thanh toán (${payments.length})` : `Payment history (${payments.length})`}
                </h2>
                <div className="paper-card divide-y">
                  {payments.map((payment) => (
                    <div key={payment.id} className="flex flex-wrap items-center justify-between gap-3 p-4">
                      <div>
                        <p className="font-semibold">
                          {methodLabel(payment.method)}
                          {payment.reference ? ` · ${payment.reference}` : ""}
                        </p>
                        <p className="text-xs text-muted-foreground">{formatAppDate(payment.paidAt)}</p>
                      </div>
                      <div className="text-right">
                        <p
                          className={`font-bold tabular-nums ${
                            payment.isReversed ? "text-muted-foreground line-through" : "text-emerald-700 dark:text-emerald-400"
                          }`}
                        >
                          {businessMoney(payment.amount, payment.currency)}
                        </p>
                        {payment.isReversed && (
                          <span className="text-[11px] font-semibold text-destructive">
                            {isVietnamese ? "Đã hoàn tác" : "Reversed"}
                          </span>
                        )}
                      </div>
                    </div>
                  ))}
                </div>
              </section>
            )}
          </>
        )}
      </div>

      {supplier && (
        <SupplierPaymentModal
          open={payOpen}
          onOpenChange={setPayOpen}
          supplierId={supplier.id}
          supplierName={supplier.name}
          initialAmount={supplier.outstandingBalance}
          maxAmount={supplier.outstandingBalance}
          currency={supplier.currency}
        />
      )}

      <Dialog open={statementOpen} onOpenChange={setStatementOpen}>
        <DialogContent className="max-h-[90vh] max-w-3xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t("supplier.statement")}</DialogTitle>
            <DialogDescription>
              {supplier?.name} · {t("supplier.weOwe")}
            </DialogDescription>
          </DialogHeader>

          <div className="flex flex-wrap items-end gap-3 rounded-xl border bg-muted/20 p-3">
            <div className="space-y-1">
              <Label htmlFor="supplier-stmt-from" className="text-xs">
                {t("statement.fromDate")}
              </Label>
              <Input
                id="supplier-stmt-from"
                type="date"
                value={fromDate}
                onChange={(e) => setFromDate(e.target.value)}
                className="h-9 w-40"
              />
            </div>
            <div className="space-y-1">
              <Label htmlFor="supplier-stmt-to" className="text-xs">
                {t("statement.toDate")}
              </Label>
              <Input
                id="supplier-stmt-to"
                type="date"
                value={toDate}
                onChange={(e) => setToDate(e.target.value)}
                className="h-9 w-40"
              />
            </div>
            <div className="flex flex-wrap items-center gap-1.5">
              <Button type="button" size="sm" variant="outline" onClick={applyLast30Days}>
                {t("statement.last30Days")}
              </Button>
              <Button type="button" size="sm" variant="outline" onClick={applyThisMonth}>
                {t("statement.thisMonth")}
              </Button>
              {(fromDate || toDate) && (
                <Button
                  type="button"
                  size="sm"
                  variant="ghost"
                  onClick={() => {
                    setFromDate("");
                    setToDate("");
                  }}
                >
                  <X className="mr-1 h-3.5 w-3.5" />
                  {t("statement.clearFilter")}
                </Button>
              )}
            </div>
          </div>

          {statementQuery.isLoading ? (
            <LoadingState label={isVietnamese ? "Đang tải sao kê…" : "Loading statement…"} />
          ) : statementQuery.isError ? (
            <QueryErrorState
              error={statementQuery.error}
              retrying={statementQuery.isFetching}
              onRetry={() => {
                void statementQuery.refetch();
              }}
            />
          ) : statementQuery.data && filteredStatement ? (
            <div className="space-y-4">
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                <div className="rounded-xl border bg-muted/20 p-3">
                  <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                    {isVietnamese ? "Tổng tiền nhập" : "Total purchased"}
                  </p>
                  <p className="mt-1 text-lg font-bold tabular-nums">
                    {businessMoney(filteredStatement.totalDebits, statementQuery.data.supplier.currency)}
                  </p>
                </div>
                <div className="rounded-xl border bg-muted/20 p-3">
                  <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                    {isVietnamese ? "Đã thanh toán" : "Total paid"}
                  </p>
                  <p className="mt-1 text-lg font-bold tabular-nums text-emerald-700 dark:text-emerald-400">
                    {businessMoney(filteredStatement.totalCredits, statementQuery.data.supplier.currency)}
                  </p>
                </div>
                <div className="rounded-xl border bg-amber-500/10 p-3">
                  <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                    {t("supplier.weOwe")}
                  </p>
                  <p className="mt-1 text-lg font-bold tabular-nums text-amber-700 dark:text-amber-300">
                    {businessMoney(filteredStatement.closingBalance, statementQuery.data.supplier.currency)}
                  </p>
                </div>
              </div>

              <div className="overflow-x-auto rounded-xl border">
                <table className="w-full text-sm">
                  <thead className="bg-muted/40 text-xs uppercase text-muted-foreground">
                    <tr>
                      <th className="px-3 py-2 text-left">{isVietnamese ? "Ngày" : "Date"}</th>
                      <th className="px-3 py-2 text-left">{isVietnamese ? "Giao dịch" : "Transaction"}</th>
                      <th className="px-3 py-2 text-right">{isVietnamese ? "Nhập hàng" : "Purchased"}</th>
                      <th className="px-3 py-2 text-right">{isVietnamese ? "Đã trả" : "Paid"}</th>
                      <th className="px-3 py-2 text-right">{isVietnamese ? "Còn nợ NCC" : "Balance"}</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y">
                    {filteredStatement.entries.length === 0 ? (
                      <tr>
                        <td colSpan={5} className="px-3 py-6 text-center text-muted-foreground">
                          {isVietnamese ? "Chưa có giao dịch trong kỳ này." : "No transactions in this period."}
                        </td>
                      </tr>
                    ) : (
                      filteredStatement.entries.map((entry, idx) => (
                        <tr key={`${entry.reference}-${idx}`}>
                          <td className="px-3 py-2 whitespace-nowrap">{formatAppDate(entry.date)}</td>
                          <td className="px-3 py-2">
                            <span className="inline-flex items-center gap-1 font-medium">
                              {entry.debit > 0 ? (
                                <ArrowUpRight className="h-3.5 w-3.5 text-amber-600" />
                              ) : (
                                <ArrowDownRight className="h-3.5 w-3.5 text-emerald-600" />
                              )}
                              {entry.reference}
                            </span>
                          </td>
                          <td className="px-3 py-2 text-right whitespace-nowrap tabular-nums">
                            {entry.debit > 0
                              ? businessMoney(entry.debit, statementQuery.data.supplier.currency)
                              : "—"}
                          </td>
                          <td className="px-3 py-2 text-right whitespace-nowrap tabular-nums text-emerald-700 dark:text-emerald-400">
                            {entry.credit > 0
                              ? businessMoney(entry.credit, statementQuery.data.supplier.currency)
                              : "—"}
                          </td>
                          <td className="px-3 py-2 text-right whitespace-nowrap font-semibold tabular-nums">
                            {businessMoney(entry.runningBalance, statementQuery.data.supplier.currency)}
                          </td>
                        </tr>
                      ))
                    )}
                  </tbody>
                </table>
              </div>

              <div className="flex justify-end">
                <Button
                  type="button"
                  onClick={() => {
                    const html = generateSupplierStatementHtml({
                      companyName: user?.companyName || "Tenvora",
                      statement: statementQuery.data,
                      entries: filteredStatement.entries,
                      totalDebits: filteredStatement.totalDebits,
                      totalCredits: filteredStatement.totalCredits,
                      closingBalance: filteredStatement.closingBalance,
                      fromDate,
                      toDate,
                      isVietnamese,
                    });
                    printSupplierStatement(html);
                  }}
                  className="gap-2"
                >
                  <Printer className="h-4 w-4" />
                  {isVietnamese ? "In sao kê" : "Print statement"}
                </Button>
              </div>
            </div>
          ) : null}
        </DialogContent>
      </Dialog>
    </DashboardLayout>
  );
}
