import { useQuery } from "@tanstack/react-query";
import { History, ArrowUpRight, ArrowDownRight, Package } from "lucide-react";
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogDescription } from "@/components/ui/dialog";
import { LoadingState } from "@/components/business/BusinessUI";
import { businessService, ProductStockMovement } from "@/services/businessService";
import { useLanguage } from "@/contexts/LanguageContext";
import { resolveLocaleTag } from "@/lib/formatting";

interface StockAdjustmentHistoryModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  productId?: string;
  productName?: string;
}

export function StockAdjustmentHistoryModal({
  open,
  onOpenChange,
  productId,
  productName,
}: StockAdjustmentHistoryModalProps) {
  const { language, t } = useLanguage();
  const locale = resolveLocaleTag(language);

  const { data: movements = [], isLoading: loadingMovements } = useQuery<ProductStockMovement[]>({
    queryKey: ["product-movements", productId],
    queryFn: () => businessService.getProductMovements(productId!),
    enabled: open && Boolean(productId),
  });

  const { data: adjustments = [], isLoading: loadingAdjustments } = useQuery({
    queryKey: ["stock-adjustments", productId],
    queryFn: () => businessService.getStockAdjustments(productId),
    enabled: open && !productId,
  });

  const isLoading = productId ? loadingMovements : loadingAdjustments;

  const movementTypeLabel = (type: string, reason?: string | null) => {
    switch (type) {
      case "sale":
        return t("products.movementSale");
      case "purchase":
        return t("products.movementPurchase");
      case "sale_amended":
        return t("products.movementSaleAmended");
      case "purchase_amended":
        return t("products.movementPurchaseAmended");
      case "sale_void":
        return reason === "amended"
          ? t("products.movementSaleAmended")
          : t("products.movementSaleVoid");
      case "purchase_void":
        return reason === "amended"
          ? t("products.movementPurchaseAmended")
          : t("products.movementPurchaseVoid");
      default:
        return t("products.movementAdjustment");
    }
  };

  const reasonLabel = (reason: string) => {
    switch (reason.trim().toLowerCase()) {
      case "physical count correction":
      case "physical_count_correction":
      case "count correction":
      case "stocktake":
        return t("stockHist.reasonCountShort");
      case "damaged goods":
      case "damaged":
        return t("stockHist.reasonDamagedShort");
      case "spoilage / expired":
      case "spoilage":
      case "expired":
        return t("stockHist.reasonSpoiledShort");
      case "loss / shrinkage":
      case "loss":
      case "shrinkage":
        return t("stockHist.reasonLossShort");
      case "internal use":
      case "internal_use":
        return t("stockHist.reasonInternalShort");
      case "return to supplier":
      case "return_to_supplier":
        return t("stockHist.reasonReturnShort");
      default:
        return reason;
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-2xl max-h-[85vh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <History className="h-5 w-5 text-primary" />
            <span>
              {productName
                ? t("stockHist.titleProduct", { name: productName })
                : t("stockHist.titleAll")}
            </span>
          </DialogTitle>
          <DialogDescription>
            {t("stockHist.desc")}
          </DialogDescription>
        </DialogHeader>

        {isLoading ? (
          <LoadingState label={t("stockHist.loading")} />
        ) : productId ? (
          movements.length === 0 ? (
            <div className="py-8 text-center text-sm text-muted-foreground">
              <Package className="h-8 w-8 mx-auto mb-2 opacity-40" />
              {t("products.noMovements")}
            </div>
          ) : (
            <div className="divide-y text-xs">
              {movements.map((mov) => (
                <div key={mov.id} className="py-3 flex items-start justify-between gap-4">
                  <div className="space-y-1">
                    <div className="flex items-center gap-2">
                      <span className="inline-flex items-center rounded-full bg-muted/60 px-2 py-0.5 text-[11px] font-semibold text-foreground">
                        {movementTypeLabel(mov.type, mov.reason)}
                      </span>
                      <span className="font-mono text-[11px] text-muted-foreground">
                        {mov.type === "adjustment" ? reasonLabel(mov.reason ?? mov.reference) : mov.reference}
                      </span>
                    </div>
                    <div className="text-muted-foreground">
                      {new Date(mov.occurredAt).toLocaleString(locale)}
                    </div>
                    {mov.notes && (
                      <p className="text-muted-foreground italic text-[11px] pt-0.5">
                        &ldquo;{mov.notes}&rdquo;
                      </p>
                    )}
                  </div>

                  <div className="text-right shrink-0">
                    <div className="flex items-center justify-end gap-1 font-bold text-sm">
                      {mov.quantityDelta > 0 ? (
                        <span className="text-emerald-600 flex items-center">
                          <ArrowUpRight className="h-4 w-4" />
                          +{mov.quantityDelta} {mov.unit}
                        </span>
                      ) : (
                        <span className="text-destructive flex items-center">
                          <ArrowDownRight className="h-4 w-4" />
                          {mov.quantityDelta} {mov.unit}
                        </span>
                      )}
                    </div>
                    {mov.quantityBefore != null && mov.quantityAfter != null && (
                      <div className="text-[11px] text-muted-foreground tabular-nums">
                        {mov.quantityBefore} &rarr; <strong>{mov.quantityAfter}</strong>
                      </div>
                    )}
                  </div>
                </div>
              ))}
            </div>
          )
        ) : adjustments.length === 0 ? (
          <div className="py-8 text-center text-sm text-muted-foreground">
            <Package className="h-8 w-8 mx-auto mb-2 opacity-40" />
            {t("stockHist.empty")}
          </div>
        ) : (
          <div className="divide-y text-xs">
            {adjustments.map((adj) => (
              <div key={adj.id} className="py-3 flex items-start justify-between gap-4">
                <div className="space-y-1">
                  <div className="flex items-center gap-2">
                    <span className="font-semibold text-foreground text-sm">
                      {adj.productName}
                    </span>
                    {adj.sku && (
                      <span className="font-mono text-[10px] text-muted-foreground bg-muted px-1.5 py-0.5 rounded">
                        {adj.sku}
                      </span>
                    )}
                  </div>
                  <div className="flex items-center gap-2 text-muted-foreground">
                    <span className="inline-flex items-center rounded-full bg-muted/60 px-2 py-0.5 text-[11px] font-medium text-foreground">
                      {reasonLabel(adj.reason)}
                    </span>
                    <span>&bull;</span>
                    <span>{new Date(adj.adjustedAt).toLocaleString(locale)}</span>
                  </div>
                  {adj.notes && (
                    <p className="text-muted-foreground italic text-[11px] pt-0.5">
                      "{adj.notes}"
                    </p>
                  )}
                </div>

                <div className="text-right shrink-0">
                  <div className="flex items-center justify-end gap-1 font-bold text-sm">
                    {adj.adjustmentQuantity > 0 ? (
                      <span className="text-emerald-600 flex items-center">
                        <ArrowUpRight className="h-4 w-4" />
                        +{adj.adjustmentQuantity}
                      </span>
                    ) : (
                      <span className="text-destructive flex items-center">
                        <ArrowDownRight className="h-4 w-4" />
                        {adj.adjustmentQuantity}
                      </span>
                    )}
                  </div>
                  <div className="text-[11px] text-muted-foreground tabular-nums">
                    {adj.quantityBefore} &rarr; <strong>{adj.quantityAfter}</strong>
                  </div>
                </div>
              </div>
            ))}
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
