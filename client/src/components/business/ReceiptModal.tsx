import { useState } from "react";
import { Printer, Copy, Check, QrCode } from "lucide-react";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogFooter } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { useLanguage } from "@/contexts/LanguageContext";
import { Sale, businessMoney } from "@/services/businessService";

interface ReceiptModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  sale: Sale | null;
  companyName?: string;
  bankBin?: string | null;
  bankAccountNumber?: string | null;
  bankAccountName?: string | null;
  receiptFooter?: string | null;
}

const SAFE_BANK_BIN = /^[A-Za-z0-9]{2,16}$/;
const SAFE_BANK_ACCOUNT = /^[A-Za-z0-9]{4,34}$/;

export function ReceiptModal({
  open,
  onOpenChange,
  sale,
  companyName = "Tenvora Store",
  bankBin,
  bankAccountNumber,
  bankAccountName,
  receiptFooter,
}: ReceiptModalProps) {
  const { isVietnamese, t } = useLanguage();
  const [copied, setCopied] = useState(false);
  const [showQr, setShowQr] = useState(false);

  if (!sale) return null;

  const isVnd = sale.currency.toUpperCase() === "VND";
  const normalizedBin = (bankBin || "").trim().toUpperCase();
  const normalizedAccount = (bankAccountNumber || "").replace(/\s+/g, "");
  const normalizedAccountName = (bankAccountName || "").trim();
  const customFooter = (receiptFooter || "").trim();
  const hasVietQr =
    isVnd &&
    SAFE_BANK_BIN.test(normalizedBin) &&
    SAFE_BANK_ACCOUNT.test(normalizedAccount);

  const qrAmount = Math.round(
    sale.outstandingBalance > 0 ? sale.outstandingBalance : sale.totalAmount,
  );
  const vietQrUrl = hasVietQr
    ? `https://img.vietqr.io/image/${encodeURIComponent(normalizedBin)}-${encodeURIComponent(normalizedAccount)}-compact2.png?amount=${qrAmount}&addInfo=${encodeURIComponent(sale.saleNumber)}${normalizedAccountName ? `&accountName=${encodeURIComponent(normalizedAccountName)}` : ""}`
    : null;

  const paymentStatusLabel = (() => {
    if (sale.status === "Voided") {
      return t("receipt.statusVoided", isVietnamese ? "Đã hủy" : "Voided");
    }
    switch (sale.paymentStatus) {
      case "Paid":
        return t("receipt.statusPaid", isVietnamese ? "Đã thanh toán" : "Paid");
      case "Partially paid":
        return t("receipt.statusPartial", isVietnamese ? "Trả một phần" : "Partially paid");
      case "Unpaid":
        return t("receipt.statusUnpaid", isVietnamese ? "Chưa thanh toán" : "Unpaid");
      default:
        return sale.paymentStatus;
    }
  })();

  const dateFormatted = new Date(sale.soldAt).toLocaleString(isVietnamese ? "vi-VN" : "en-US", {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
  });

  const handlePrint = () => {
    window.print();
  };

  const handleCopyText = async () => {
    const lines = [
      `=== ${companyName.toUpperCase()} ===`,
      `${isVietnamese ? "HÓA ĐƠN BÁN HÀNG" : "SALES RECEIPT"}`,
      `${isVietnamese ? "Mã đơn" : "Invoice"}: ${sale.saleNumber}`,
      `${isVietnamese ? "Ngày" : "Date"}: ${dateFormatted}`,
      `${isVietnamese ? "Khách hàng" : "Customer"}: ${sale.customerName}`,
      `${isVietnamese ? "Trạng thái" : "Status"}: ${paymentStatusLabel}`,
      "--------------------------------",
      ...sale.items.map(
        (item) =>
          `${item.productName} (${item.quantity} ${item.unit} x ${businessMoney(item.unitPrice, sale.currency)}) = ${businessMoney(item.lineTotal, sale.currency)}`
      ),
      "--------------------------------",
      `${isVietnamese ? "Tổng tiền" : "Total"}: ${businessMoney(sale.totalAmount, sale.currency)}`,
      `${isVietnamese ? "Đã trả" : "Paid"}: ${businessMoney(sale.paidAmount, sale.currency)}`,
      `${isVietnamese ? "Còn nợ" : "Balance Due"}: ${businessMoney(sale.outstandingBalance, sale.currency)}`,
      sale.notes ? `${isVietnamese ? "Ghi chú" : "Notes"}: ${sale.notes}` : "",
      "--------------------------------",
      customFooter || (isVietnamese ? "Cảm ơn quý khách!" : "Thank you for your business!"),
    ]
      .filter(Boolean)
      .join("\n");

    try {
      await navigator.clipboard.writeText(lines);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch {
      // Fallback
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-md max-h-[90vh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <Printer className="h-5 w-5 text-primary" />
            {isVietnamese ? "Hóa đơn / Phiếu bán hàng" : "Sales Receipt"}
          </DialogTitle>
          <DialogDescription>
            {isVietnamese ? "Xem, sao chép hoặc in phiếu bán hàng này." : "Review, copy, or print this sales receipt."}
          </DialogDescription>
        </DialogHeader>

        {/* Printable thermal receipt layout */}
        <div className="relative mt-1 rounded-xl border bg-card p-4 font-mono text-xs sm:text-sm leading-relaxed shadow-sm" id="printable-receipt">
          <div className="text-center space-y-0.5 pb-2.5 border-b border-dashed border-border/80">
            <h3 className="font-bold text-sm tracking-wide text-foreground uppercase">{companyName}</h3>
            <p className="text-[11px] text-muted-foreground">{isVietnamese ? "PHIẾU BÁN HÀNG" : "SALES RECEIPT"}</p>
            <p className="text-xs font-semibold text-foreground/80">{sale.saleNumber}</p>
          </div>

          <div className="py-2.5 text-xs space-y-1 border-b border-dashed border-border/80 text-muted-foreground">
            <div className="flex justify-between">
              <span>{isVietnamese ? "Thời gian:" : "Date:"}</span>
              <span className="font-medium text-foreground">{dateFormatted}</span>
            </div>
            <div className="flex justify-between">
              <span>{isVietnamese ? "Khách hàng:" : "Customer:"}</span>
              <span className="font-medium text-foreground">{sale.customerName}</span>
            </div>
            <div className="flex justify-between">
              <span>{isVietnamese ? "Trạng thái:" : "Status:"}</span>
              <span className="font-semibold text-foreground">{paymentStatusLabel}</span>
            </div>
          </div>

          {/* Items */}
          <div className="py-2.5 border-b border-dashed border-border/80 space-y-1.5">
            <div className="flex justify-between text-xs font-bold text-muted-foreground">
              <span>{isVietnamese ? "Mặt hàng" : "Item"}</span>
              <span>{isVietnamese ? "Thành tiền" : "Total"}</span>
            </div>
            {sale.items.map((item) => (
              <div key={item.id} className="text-xs">
                <div className="flex justify-between font-medium text-foreground">
                  <span>{item.productName}</span>
                  <span>{businessMoney(item.lineTotal, sale.currency)}</span>
                </div>
                <div className="text-[11px] text-muted-foreground">
                  {item.quantity} {item.unit} × {businessMoney(item.unitPrice, sale.currency)}
                </div>
              </div>
            ))}
          </div>

          {/* Summary */}
          <div className="pt-2.5 space-y-1 text-xs">
            <div className="flex justify-between font-bold text-foreground text-sm">
              <span>{isVietnamese ? "TỔNG TIỀN:" : "TOTAL:"}</span>
              <span>{businessMoney(sale.totalAmount, sale.currency)}</span>
            </div>
            <div className="flex justify-between text-muted-foreground">
              <span>{isVietnamese ? "Đã thanh toán:" : "Amount Paid:"}</span>
              <span className="font-medium text-foreground">{businessMoney(sale.paidAmount, sale.currency)}</span>
            </div>
            <div className="flex justify-between font-bold text-sm">
              <span className={sale.outstandingBalance > 0 ? "text-amber-600 dark:text-amber-400" : "text-emerald-600 dark:text-emerald-400"}>
                {isVietnamese ? "Còn nợ:" : "Balance Due:"}
              </span>
              <span className={sale.outstandingBalance > 0 ? "text-amber-600 dark:text-amber-400" : "text-emerald-600 dark:text-emerald-400"}>
                {businessMoney(sale.outstandingBalance, sale.currency)}
              </span>
            </div>
          </div>

          {sale.notes && (
            <div className="mt-2.5 pt-2 border-t border-dashed border-border/80 text-[11px] text-muted-foreground italic">
              {isVietnamese ? "Ghi chú: " : "Note: "}{sale.notes}
            </div>
          )}

          {/* Dynamic VietQR Payment Code — only when tenant bank settings are configured */}
          {vietQrUrl && showQr && (
            <div className="mt-3 pt-3 border-t border-dashed border-border/80 text-center space-y-1">
              <p className="text-[11px] font-bold uppercase tracking-wider text-foreground">
                {t("receipt.scanVietQr", isVietnamese ? "Quét mã VietQR chuyển khoản" : "Scan VietQR to Pay")}
              </p>
              <div className="flex justify-center py-1">
                <img
                  src={vietQrUrl}
                  alt="VietQR"
                  className="h-28 w-28 object-contain rounded-lg border bg-white p-1"
                  loading="lazy"
                />
              </div>
              <p className="text-[10px] text-muted-foreground font-medium">
                {normalizedBin} · {normalizedAccount}
                {normalizedAccountName ? ` · ${normalizedAccountName}` : ""}
              </p>
              <p className="text-[10px] text-muted-foreground font-medium">
                {sale.saleNumber} · {businessMoney(qrAmount, sale.currency)}
              </p>
            </div>
          )}

          <div className="mt-3 pt-2.5 border-t border-dashed border-border/80 text-center text-[11px] text-muted-foreground">
            {customFooter || (isVietnamese ? "Cảm ơn quý khách và hẹn gặp lại!" : "Thank you for your business!")}
          </div>
        </div>

        {isVnd && !hasVietQr && (
          <p className="text-xs text-muted-foreground">
            {t(
              "receipt.configureVietQrHint",
              isVietnamese
                ? "Thêm tài khoản ngân hàng trong Cài đặt để hiện mã VietQR trên phiếu bán hàng."
                : "Add your bank account in Settings to show a VietQR payment code on receipts."
            )}
          </p>
        )}

        <DialogFooter className="flex-row justify-end gap-2 mt-3">
          {hasVietQr && (
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => setShowQr(!showQr)}
              className="gap-1.5 text-xs"
            >
              <QrCode className="h-3.5 w-3.5" />
              {showQr ? (isVietnamese ? "Ẩn QR" : "Hide QR") : "VietQR"}
            </Button>
          )}
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={handleCopyText}
            className="gap-1.5 text-xs"
          >
            {copied ? <Check className="h-3.5 w-3.5 text-emerald-500" /> : <Copy className="h-3.5 w-3.5" />}
            {copied ? (isVietnamese ? "Đã chép!" : "Copied!") : (isVietnamese ? "Sao chép" : "Copy")}
          </Button>
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={handlePrint}
            className="gap-1.5 text-xs"
          >
            <Printer className="h-3.5 w-3.5" />
            {isVietnamese ? "In" : "Print"}
          </Button>
          <Button
            type="button"
            size="sm"
            onClick={() => onOpenChange(false)}
            className="text-xs font-semibold"
          >
            {isVietnamese ? "Đóng" : "Done"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
