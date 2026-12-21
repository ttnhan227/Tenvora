import { Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { useLanguage } from "@/contexts/LanguageContext";

interface SafeDeleteDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  recordType: string;
  recordName: string;
  historyAware?: boolean;
  isPending?: boolean;
  onConfirm: () => void;
}

export function SafeDeleteDialog({
  open,
  onOpenChange,
  recordType,
  recordName,
  historyAware = false,
  isPending = false,
  onConfirm,
}: SafeDeleteDialogProps) {
  const { t } = useLanguage();

  return (
    <Dialog open={open} onOpenChange={(nextOpen) => !isPending && onOpenChange(nextOpen)}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2 text-destructive">
            <Trash2 className="h-5 w-5" />
            {t("safeDelete.title", { type: recordType })}
          </DialogTitle>
          <DialogDescription>
            {t("safeDelete.desc")}
          </DialogDescription>
        </DialogHeader>
        <div className="space-y-3 text-sm text-muted-foreground">
          <p>
            {t("safeDelete.confirmText", { name: recordName })}
          </p>
          <p className="rounded-xl border border-amber-500/30 bg-amber-500/10 p-3 text-foreground">
            {historyAware ? t("safeDelete.historyAware") : t("safeDelete.permanent")}
          </p>
        </div>
        <DialogFooter>
          <Button type="button" variant="outline" onClick={() => onOpenChange(false)} disabled={isPending}>
            {t("common.cancel")}
          </Button>
          <Button type="button" variant="destructive" onClick={onConfirm} disabled={isPending}>
            {isPending ? t("safeDelete.deleting") : t("safeDelete.deleteBtn", { type: recordType })}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
