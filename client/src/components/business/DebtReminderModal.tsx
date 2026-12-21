import { useState } from "react";
import { Check, Copy, MessageCircle, Phone, Send, Smartphone } from "lucide-react";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { useLanguage } from "@/contexts/LanguageContext";
import { resolveLocaleTag } from "@/lib/formatting";
import { BusinessCustomer, businessMoney, Sale } from "@/services/businessService";
import { toast } from "sonner";

interface DebtReminderModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  customer: BusinessCustomer;
  sales: Sale[];
  storeName?: string;
}

export function DebtReminderModal({
  open,
  onOpenChange,
  customer,
  sales,
  storeName,
}: DebtReminderModalProps) {
  const { language, t } = useLanguage();
  const [copied, setCopied] = useState(false);
  const locale = resolveLocaleTag(language);
  const resolvedStoreName = storeName ?? t("debtReminder.defaultStoreName");

  const unpaidSales = sales.filter((s) => s.status === "Posted" && s.outstandingBalance > 0);
  const todayStr = new Date().toLocaleDateString(locale, {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  });

  const cleanPhone = customer.phone?.replace(/[^0-9+]/g, "") || "";

  const invoiceLines = unpaidSales
    .map((s) =>
      t("debtReminder.invoiceLine", {
        number: s.saleNumber,
        date: new Date(s.soldAt).toLocaleDateString(locale),
        amount: businessMoney(s.outstandingBalance, s.currency),
      })
    )
    .join("\n");

  const defaultMessage = [
    t("debtReminder.greeting", { customer: customer.name }),
    t("debtReminder.intro", { store: resolvedStoreName, date: todayStr }),
    "",
    t("debtReminder.totalLine", { amount: businessMoney(customer.outstandingBalance, customer.currency) }),
    t("debtReminder.invoicesHeader"),
    invoiceLines,
    "",
    t("debtReminder.closing"),
  ].join("\n");

  const [messageText, setMessageText] = useState(defaultMessage);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(messageText);
      setCopied(true);
      toast.success(t("debtReminder.copiedToast"));
      setTimeout(() => setCopied(false), 2000);
    } catch {
      toast.error(t("debtReminder.copyFailedToast"));
    }
  };

  const handleOpenZalo = () => {
    handleCopy();
    if (cleanPhone) {
      window.open(`https://zalo.me/${cleanPhone}`, "_blank", "noopener,noreferrer");
    } else {
      window.open("https://chat.zalo.me", "_blank", "noopener,noreferrer");
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-md sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <MessageCircle className="h-5 w-5 text-sky-600 dark:text-sky-400" />
            {t("debtReminder.title")}
          </DialogTitle>
          <DialogDescription>
            {t("debtReminder.desc", { name: customer.name })}
          </DialogDescription>
        </DialogHeader>

        <div className="space-y-4 py-2">
          <div className="rounded-xl border border-sky-200 bg-sky-50/60 p-3.5 text-xs dark:border-sky-900/50 dark:bg-sky-950/20">
            <div className="flex justify-between items-center font-medium">
              <span>{t("reportGen.colCustomer")}: <strong>{customer.name}</strong></span>
              <span className="text-amber-700 dark:text-amber-400 font-bold">
                {businessMoney(customer.outstandingBalance, customer.currency)}
              </span>
            </div>
            {customer.phone && (
              <p className="mt-1 text-muted-foreground flex items-center gap-1.5">
                <Phone className="h-3 w-3" /> {customer.phone}
              </p>
            )}
          </div>

          <div>
            <label className="text-xs font-semibold text-foreground block mb-1.5">
              {t("debtReminder.messageLabel")}
            </label>
            <Textarea
              value={messageText}
              onChange={(e) => setMessageText(e.target.value)}
              rows={8}
              className="font-mono text-xs leading-relaxed resize-none bg-background"
            />
          </div>
        </div>

        <DialogFooter className="flex-col sm:flex-row gap-2">
          <Button type="button" variant="outline" onClick={handleCopy} className="gap-1.5 text-xs">
            {copied ? <Check className="h-3.5 w-3.5 text-emerald-600" /> : <Copy className="h-3.5 w-3.5" />}
            {copied ? t("receipt.copiedExclaim") : t("debtReminder.copyBtn")}
          </Button>

          {cleanPhone && (
            <Button
              type="button"
              variant="outline"
              asChild
              className="gap-1.5 text-xs"
            >
              <a href={`sms:${cleanPhone}?body=${encodeURIComponent(messageText)}`}>
                <Smartphone className="h-3.5 w-3.5" />
                {t("debtReminder.sendSms")}
              </a>
            </Button>
          )}

          <Button
            type="button"
            onClick={handleOpenZalo}
            className="gap-1.5 text-xs bg-sky-600 hover:bg-sky-700 text-white font-semibold"
          >
            <MessageCircle className="h-3.5 w-3.5" />
            {t("debtReminder.openZalo")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
