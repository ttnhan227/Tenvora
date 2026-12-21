import { FormEvent, useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { SlidersHorizontal, AlertCircle, ArrowRight } from "lucide-react";
import { toast } from "sonner";
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle, DialogDescription } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { apiError, businessService, Product } from "@/services/businessService";
import { useLanguage } from "@/contexts/LanguageContext";

interface StockAdjustmentModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  product: Product | null;
  onSuccess?: () => void;
}

export function StockAdjustmentModal({
  open,
  onOpenChange,
  product,
  onSuccess,
}: StockAdjustmentModalProps) {
  const { t } = useLanguage();
  const queryClient = useQueryClient();

  const [adjustmentType, setAdjustmentType] = useState<"adjust" | "set">("set");
  const [adjustQty, setAdjustQty] = useState<number>(0);
  const [newTotalQty, setNewTotalQty] = useState<number>(product?.stockQuantity ?? 0);
  const [reason, setReason] = useState<string>("Physical Count Correction");
  const [notes, setNotes] = useState<string>("");

  const currentStock = product?.stockQuantity ?? 0;

  useEffect(() => {
    if (open && product) {
      setAdjustmentType("set");
      setNewTotalQty(product.stockQuantity ?? 0);
      setAdjustQty(0);
      setNotes("");
    }
  }, [open, product]);

  const calculatedAdjustment = adjustmentType === "adjust"
    ? adjustQty
    : newTotalQty - currentStock;

  const resultStock = adjustmentType === "set" ? newTotalQty : currentStock + calculatedAdjustment;

  const mutation = useMutation({
    mutationFn: () =>
      businessService.createStockAdjustment(
        adjustmentType === "set"
          ? {
              productId: product!.id,
              adjustmentQuantity: 0,
              targetQuantity: newTotalQty,
              reason,
              notes: notes || undefined,
            }
          : {
              productId: product!.id,
              adjustmentQuantity: adjustQty,
              reason,
              notes: notes || undefined,
            },
      ),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["products"] });
      queryClient.invalidateQueries({ queryKey: ["products-paged"] });
      queryClient.invalidateQueries({ queryKey: ["stock-adjustments"] });
      queryClient.invalidateQueries({ queryKey: ["product-movements"] });
      queryClient.invalidateQueries({ queryKey: ["business-dashboard"] });
      toast.success(
        t("stockAdj.toastSuccess", { name: product?.name ?? "" }),
        {
          description: t("stockAdj.toastDesc", { qty: resultStock, unit: product?.unit ?? "" }),
        }
      );
      onOpenChange(false);
      onSuccess?.();
    },
    onError: (error) => {
      toast.error(apiError(error, t("stockAdj.toastError")));
    },
  });

  const handleSubmit = (e: FormEvent) => {
    e.preventDefault();
    if (!product) return;
    if (calculatedAdjustment === 0) {
      toast.error(t("stockAdj.errZero"));
      return;
    }
    if (resultStock < 0) {
      toast.error(t("stockAdj.errNegative"));
      return;
    }
    mutation.mutate();
  };

  const reasons = [
    { value: "Physical Count Correction", label: t("stockAdj.reasonCount") },
    { value: "Damaged Goods", label: t("stockAdj.reasonDamaged") },
    { value: "Spoilage / Expired", label: t("stockAdj.reasonSpoiled") },
    { value: "Loss / Shrinkage", label: t("stockAdj.reasonLoss") },
    { value: "Internal Use", label: t("stockAdj.reasonInternal") },
    { value: "Return to Supplier", label: t("stockAdj.reasonReturn") },
    { value: "Other", label: t("stockAdj.reasonOther") },
  ];

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <SlidersHorizontal className="h-5 w-5 text-primary" />
            <span>{t("stockAdj.modalTitle")}</span>
          </DialogTitle>
          <DialogDescription>
            {t("stockAdj.modalDesc", { name: product?.name ?? "" })}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4 pt-1">
          {/* Current Stock Banner */}
          <div className="flex items-center justify-between rounded-xl bg-muted/40 p-3 border">
            <span className="text-xs text-muted-foreground font-medium">
              {t("stockAdj.currentStock")}
            </span>
            <span className="font-bold text-foreground text-sm">
              {currentStock} {product?.unit}
            </span>
          </div>

          {/* Mode Switcher */}
          <div className="flex rounded-lg border bg-muted/30 p-1 text-xs">
            <button
              type="button"
              onClick={() => {
                setAdjustmentType("set");
                setNewTotalQty(currentStock);
              }}
              className={`flex-1 py-1.5 rounded-md font-medium transition-all ${
                adjustmentType === "set"
                  ? "bg-card text-foreground shadow-sm font-semibold"
                  : "text-muted-foreground hover:text-foreground"
              }`}
            >
              {t("stockAdj.modeSet")}
            </button>
            <button
              type="button"
              onClick={() => setAdjustmentType("adjust")}
              className={`flex-1 py-1.5 rounded-md font-medium transition-all ${
                adjustmentType === "adjust"
                  ? "bg-card text-foreground shadow-sm font-semibold"
                  : "text-muted-foreground hover:text-foreground"
              }`}
            >
              {t("stockAdj.modeAdjust")}
            </button>
          </div>

          {adjustmentType === "adjust" ? (
            <div className="space-y-2">
              <Label htmlFor="adjust-qty">
                {t("stockAdj.qtyChangeLabel")} *
              </Label>
              <Input
                id="adjust-qty"
                type="number"
                step="any"
                required
                value={adjustQty === 0 ? "" : adjustQty}
                onChange={(e) => setAdjustQty(e.target.value === "" ? 0 : Number(e.target.value))}
                placeholder={t("stockAdj.qtyChangePlaceholder")}
              />
            </div>
          ) : (
            <div className="space-y-2">
              <Label htmlFor="new-total-qty">
                {t("stockAdj.actualCountLabel")} *
              </Label>
              <Input
                id="new-total-qty"
                type="number"
                min="0"
                step="any"
                required
                value={newTotalQty === 0 ? "" : newTotalQty}
                onChange={(e) => setNewTotalQty(e.target.value === "" ? 0 : Number(e.target.value))}
                placeholder="0"
              />
            </div>
          )}

          {/* Reason Selection */}
          <div className="space-y-2">
            <Label htmlFor="adjust-reason">{t("stockAdj.reasonLabel")} *</Label>
            <Select value={reason} onValueChange={setReason}>
              <SelectTrigger id="adjust-reason">
                <SelectValue placeholder={t("stockAdj.selectReason")} />
              </SelectTrigger>
              <SelectContent>
                {reasons.map((r) => (
                  <SelectItem key={r.value} value={r.value}>
                    {r.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {/* Notes */}
          <div className="space-y-2">
            <Label htmlFor="adjust-notes">{t("stockAdj.notesLabel")}</Label>
            <Textarea
              id="adjust-notes"
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
              placeholder={t("stockAdj.notesPlaceholder")}
              rows={2}
            />
          </div>

          {/* Live Preview Card */}
          <div className="rounded-xl border p-3 bg-muted/20 space-y-1 text-xs">
            <div className="font-semibold text-muted-foreground uppercase tracking-wider text-[10px]">
              {t("stockAdj.previewLabel")}
            </div>
            <div className="flex items-center justify-between font-medium">
              <span className="text-muted-foreground">{currentStock}</span>
              <span
                className={`font-semibold ${
                  calculatedAdjustment > 0
                    ? "text-emerald-600"
                    : calculatedAdjustment < 0
                    ? "text-destructive"
                    : "text-muted-foreground"
                }`}
              >
                {calculatedAdjustment > 0 ? `+${calculatedAdjustment}` : calculatedAdjustment}
              </span>
              <ArrowRight className="h-3.5 w-3.5 text-muted-foreground" />
              <span
                className={`font-bold ${
                  resultStock < 0 ? "text-destructive" : "text-foreground"
                }`}
              >
                {resultStock} {product?.unit}
              </span>
            </div>
            {resultStock < 0 && (
              <div className="flex items-center gap-1.5 text-destructive pt-1 font-semibold">
                <AlertCircle className="h-3.5 w-3.5" />
                <span>{t("stockAdj.negativeAlert")}</span>
              </div>
            )}
          </div>

          <DialogFooter className="pt-2">
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              type="submit"
              disabled={mutation.isPending || calculatedAdjustment === 0 || resultStock < 0}
            >
              {mutation.isPending
                ? t("common.saving")
                : t("stockAdj.saveBtn")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
