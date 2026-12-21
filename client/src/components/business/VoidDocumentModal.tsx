import { FormEvent, useState } from "react";
import { AlertCircle, Ban } from "lucide-react";
import { toast } from "sonner";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { apiError } from "@/services/businessService";
import { useLanguage } from "@/contexts/LanguageContext";

interface VoidDocumentModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  documentType: "sale" | "purchase";
  documentNumber: string;
  totalAmountFormatted: string;
  hasPayments: boolean;
  onConfirm: (options: { reversePayments: boolean; reason?: string }) => Promise<unknown>;
}

export function VoidDocumentModal({
  open,
  onOpenChange,
  documentType,
  documentNumber,
  totalAmountFormatted,
  hasPayments,
  onConfirm,
}: VoidDocumentModalProps) {
  const { t } = useLanguage();
  const [reversePayments, setReversePayments] = useState(true);
  const [reason, setReason] = useState("");
  const [isPending, setIsPending] = useState(false);

  const isSale = documentType === "sale";

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setIsPending(true);
    try {
      await onConfirm({ reversePayments, reason: reason || undefined });
      toast.success(t("voidModal.toastSuccess", { number: documentNumber }));
      onOpenChange(false);
      setReason("");
    } catch (err) {
      toast.error(apiError(err, t("voidModal.toastError")));
    } finally {
      setIsPending(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2 text-destructive">
            <Ban className="h-5 w-5" />
            <span>
              {isSale
                ? t("voidModal.titleSale", { number: documentNumber })
                : t("voidModal.titlePurchase", { number: documentNumber })}
            </span>
          </DialogTitle>
          <DialogDescription>
            {t("voidModal.desc")}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4 pt-2">
          {/* Summary Box */}
          <div className="rounded-xl border border-destructive/20 bg-destructive/5 p-3.5 space-y-1 text-xs">
            <div className="flex justify-between items-center">
              <span className="text-muted-foreground">{t("voidModal.docNumber")}:</span>
              <strong className="font-mono text-sm">{documentNumber}</strong>
            </div>
            <div className="flex justify-between items-center">
              <span className="text-muted-foreground">{t("voidModal.totalAmount")}:</span>
              <strong className="text-sm font-serif tabular-nums text-foreground">{totalAmountFormatted}</strong>
            </div>
          </div>

          {/* Inventory impact notice */}
          <div className="flex items-start gap-2 rounded-lg bg-muted/40 p-2.5 text-xs text-muted-foreground border">
            <AlertCircle className="h-4 w-4 shrink-0 text-amber-600 mt-0.5" />
            <span>
              {isSale ? t("voidModal.inventorySale") : t("voidModal.inventoryPurchase")}
            </span>
          </div>

          {/* Reverse payments checkbox */}
          {hasPayments && (
            <label className="flex items-start gap-2.5 rounded-xl border p-3 text-xs cursor-pointer hover:bg-muted/30">
              <input
                type="checkbox"
                checked={reversePayments}
                onChange={(e) => setReversePayments(e.target.checked)}
                className="mt-0.5 h-4 w-4 rounded border-input text-primary accent-primary cursor-pointer focus:ring-2 focus:ring-ring focus:ring-offset-2"
              />
              <div className="space-y-0.5">
                <span className="font-medium text-foreground">
                  {t("voidModal.reversePaymentsLabel")}
                </span>
                <p className="text-[11px] text-muted-foreground">
                  {t("voidModal.reversePaymentsHint")}
                </p>
              </div>
            </label>
          )}

          {/* Reason */}
          <div className="space-y-2">
            <Label htmlFor="void-reason">{t("voidModal.reasonLabel")}</Label>
            <Textarea
              id="void-reason"
              rows={2}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder={t("voidModal.reasonPlaceholder")}
            />
          </div>

          <DialogFooter className="pt-2">
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" variant="destructive" disabled={isPending}>
              {isPending ? t("common.saving") : t("voidModal.confirmBtn")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
