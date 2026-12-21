import { FormEvent, useState } from "react";
import { Undo2, AlertTriangle } from "lucide-react";
import { toast } from "sonner";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { apiError, businessMoney } from "@/services/businessService";
import { useLanguage } from "@/contexts/LanguageContext";

interface PaymentReversalModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  paymentId: string;
  paymentAmount: number;
  paymentCurrency: string;
  paymentMethod: string;
  referenceDocNumber?: string;
  onConfirm: (reason: string) => Promise<unknown>;
  title?: string;
}

export function PaymentReversalModal({
  open,
  onOpenChange,
  paymentAmount,
  paymentCurrency,
  paymentMethod,
  referenceDocNumber,
  onConfirm,
  title,
}: PaymentReversalModalProps) {
  const { t } = useLanguage();
  const [reason, setReason] = useState("");
  const [isPending, setIsPending] = useState(false);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setIsPending(true);
    try {
      await onConfirm(reason);
      toast.success(
        t("reversal.toastSuccess", { amount: businessMoney(paymentAmount, paymentCurrency) })
      );
      onOpenChange(false);
      setReason("");
    } catch (err) {
      toast.error(apiError(err, t("reversal.toastError")));
    } finally {
      setIsPending(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2 text-destructive">
            <Undo2 className="h-5 w-5" />
            <span>{title ?? t("reversal.title")}</span>
          </DialogTitle>
          <DialogDescription>
            {t("reversal.desc")}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4 pt-2">
          {/* Payment Summary Box */}
          <div className="rounded-xl border border-destructive/20 bg-destructive/5 p-3.5 space-y-1 text-xs">
            <div className="flex justify-between items-center">
              <span className="text-muted-foreground">{t("reversal.amountLabel")}:</span>
              <strong className="text-base text-destructive font-serif tabular-nums">
                {businessMoney(paymentAmount, paymentCurrency)}
              </strong>
            </div>
            <div className="flex justify-between items-center text-muted-foreground">
              <span>{t("Method")}:</span>
              <span>{paymentMethod}</span>
            </div>
            {referenceDocNumber && (
              <div className="flex justify-between items-center text-muted-foreground">
                <span>{t("voidModal.docNumber")}:</span>
                <span className="font-mono">{referenceDocNumber}</span>
              </div>
            )}
          </div>

          <div className="space-y-2">
            <Label htmlFor="reversal-reason">{t("reversal.reasonLabel")} *</Label>
            <Textarea
              id="reversal-reason"
              required
              rows={2}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder={t("reversal.reasonPlaceholder")}
            />
          </div>

          <div className="flex items-start gap-2 rounded-lg bg-amber-50 dark:bg-amber-950/30 p-2.5 text-xs text-amber-800 dark:text-amber-300 border border-amber-200 dark:border-amber-900/40">
            <AlertTriangle className="h-4 w-4 shrink-0 mt-0.5" />
            <span>
              {t("reversal.notice")}
            </span>
          </div>

          <DialogFooter className="pt-2">
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" variant="destructive" disabled={isPending || !reason.trim()}>
              {isPending ? t("common.saving") : t("reversal.confirmBtn")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
