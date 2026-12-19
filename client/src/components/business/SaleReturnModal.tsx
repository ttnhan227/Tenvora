import { FormEvent, useEffect, useMemo, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { RotateCcw } from "lucide-react";
import { toast } from "sonner";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useLanguage } from "@/contexts/LanguageContext";
import { queryKeys } from "@/lib/queryKeys";
import { apiError, businessMoney, businessService, Sale } from "@/services/businessService";

interface SaleReturnModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  sale: Sale | null;
  onSuccess?: () => void;
}

export function SaleReturnModal({ open, onOpenChange, sale, onSuccess }: SaleReturnModalProps) {
  const { t } = useLanguage();
  const queryClient = useQueryClient();

  const [quantities, setQuantities] = useState<Record<string, number>>({});
  const [restockInventory, setRestockInventory] = useState(true);
  const [reason, setReason] = useState("");

  const returnedByItem = useMemo(() => {
    const map: Record<string, number> = {};
    for (const ret of sale?.returns ?? []) {
      for (const item of ret.items) {
        map[item.saleItemId] = (map[item.saleItemId] ?? 0) + item.quantity;
      }
    }
    return map;
  }, [sale]);

  useEffect(() => {
    if (open && sale) {
      const initial: Record<string, number> = {};
      for (const item of sale.items) {
        initial[item.id] = 0;
      }
      setQuantities(initial);
      setRestockInventory(true);
      setReason("");
    }
  }, [open, sale]);

  const selectedItems = useMemo(() => {
    if (!sale) return [];
    return sale.items
      .map((item) => ({
        saleItemId: item.id,
        quantity: quantities[item.id] ?? 0,
        unitPrice: item.unitPrice,
      }))
      .filter((x) => x.quantity > 0);
  }, [sale, quantities]);

  const returnTotal = useMemo(() => {
    if (!sale) return 0;
    const raw = selectedItems.reduce((sum, x) => sum + x.quantity * x.unitPrice, 0);
    const maxAllowed = Math.max(0, sale.totalAmount - (sale.returnedAmount ?? 0));
    return Math.min(raw, maxAllowed);
  }, [sale, selectedItems]);

  const mutation = useMutation({
    mutationFn: () => {
      if (!sale) throw new Error("Missing sale");
      return businessService.createSaleReturn(sale.id, {
        items: selectedItems.map((x) => ({ saleItemId: x.saleItemId, quantity: x.quantity })),
        restockInventory,
        reason: reason.trim() || undefined,
      });
    },
    onSuccess: (ret) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.sales });
      queryClient.invalidateQueries({ queryKey: queryKeys.salesPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.customers });
      queryClient.invalidateQueries({ queryKey: queryKeys.customersPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.products });
      queryClient.invalidateQueries({ queryKey: queryKeys.productsPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.productsSummary });
      queryClient.invalidateQueries({ queryKey: queryKeys.dashboard() });
      queryClient.invalidateQueries({ queryKey: queryKeys.debtAging });
      if (sale?.customerId) {
        queryClient.invalidateQueries({ queryKey: queryKeys.customer(sale.customerId) });
        queryClient.invalidateQueries({ queryKey: queryKeys.customerStatement(sale.customerId) });
      }
      toast.success(t("returns.successTitle"), {
        description: `${ret.returnNumber} · ${businessMoney(ret.totalReturnAmount, sale?.currency ?? "VND")}`,
      });
      onOpenChange(false);
      onSuccess?.();
    },
    onError: (err) => {
      toast.error(apiError(err, t("returns.errorFallback")));
    },
  });

  if (!sale) return null;

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <RotateCcw className="h-4 w-4 text-primary" />
            {t("returns.title")} · {sale.saleNumber}
          </DialogTitle>
          <DialogDescription>{t("returns.subtitle")}</DialogDescription>
        </DialogHeader>

        <form
          className="space-y-4"
          onSubmit={(e: FormEvent) => {
            e.preventDefault();
            if (selectedItems.length === 0) return;
            mutation.mutate();
          }}
        >
          <div className="space-y-2.5">
            {sale.items.map((item) => {
              const alreadyReturned = returnedByItem[item.id] ?? 0;
              const maxQty = Math.max(0, item.quantity - alreadyReturned);
              const val = quantities[item.id] ?? 0;
              return (
                <div
                  key={item.id}
                  className="flex items-center justify-between gap-3 rounded-xl border bg-muted/20 p-3"
                >
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold">{item.productName}</p>
                    <p className="text-xs text-muted-foreground">
                      {t("returns.maxQty")}: {maxQty} {item.unit} · {businessMoney(item.unitPrice, sale.currency)}
                      {alreadyReturned > 0 ? ` · ${t("returns.alreadyReturned")}: ${alreadyReturned}` : ""}
                    </p>
                  </div>
                  <div className="w-24 shrink-0">
                    <Label htmlFor={`ret-qty-${item.id}`} className="sr-only">
                      {item.productName}
                    </Label>
                    <Input
                      id={`ret-qty-${item.id}`}
                      type="number"
                      min="0"
                      max={maxQty}
                      step="any"
                      disabled={maxQty <= 0}
                      value={val === 0 ? "" : val}
                      placeholder="0"
                      onChange={(e) => {
                        const next = e.target.value === "" ? 0 : Math.min(maxQty, Math.max(0, Number(e.target.value)));
                        setQuantities((prev) => ({ ...prev, [item.id]: next }));
                      }}
                    />
                  </div>
                </div>
              );
            })}
          </div>

          <label className="flex cursor-pointer items-center gap-3 rounded-xl border bg-secondary/30 p-3 text-sm font-medium">
            <input
              type="checkbox"
              checked={restockInventory}
              onChange={(e) => setRestockInventory(e.target.checked)}
              className="h-4 w-4 rounded border-input accent-primary"
            />
            <span>{t("returns.restockLabel")}</span>
          </label>

          <div className="space-y-1.5">
            <Label htmlFor="return-reason">{t("returns.reasonLabel")}</Label>
            <Textarea
              id="return-reason"
              rows={2}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder={t("returns.reasonPlaceholder")}
            />
          </div>

          <div className="flex items-center justify-between rounded-xl bg-secondary/60 px-4 py-3 text-sm">
            <span className="font-medium">{t("returns.totalLabel")}</span>
            <strong className="text-base tabular-nums">
              {businessMoney(returnTotal, sale.currency)}
            </strong>
          </div>

          <DialogFooter className="gap-2 sm:gap-0">
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={mutation.isPending || selectedItems.length === 0 || returnTotal <= 0}>
              {mutation.isPending ? t("common.saving") : t("returns.confirm")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
