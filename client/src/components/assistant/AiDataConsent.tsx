import { useEffect, useRef, useState } from "react";
import { useAuth } from "@/contexts/AuthContext";
import { useLanguage } from "@/contexts/LanguageContext";
import { registerAiConsentHandler } from "@/lib/aiConsent";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogTitle } from "@/components/ui/dialog";

export function AiDataConsent() {
  const { user } = useAuth();
  const { t } = useLanguage();
  const [open, setOpen] = useState(false);
  const finish = useRef<(accepted: boolean) => void>();

  useEffect(() => {
    let accepted = false;
    const accountId = user?.id;
    let pending: Promise<boolean> | undefined;
    setOpen(false);
    const unregister = registerAiConsentHandler(() => {
      if (!accountId) return Promise.resolve(false);
      if (accepted) return Promise.resolve(true);
      if (!pending) {
        pending = new Promise<boolean>((resolve) => {
          finish.current = (allow) => {
            accepted = allow;
            pending = undefined;
            finish.current = undefined;
            setOpen(false);
            resolve(allow);
          };
        });
        setOpen(true);
      }
      return pending;
    });
    return () => { unregister(); finish.current?.(false); };
  }, [user?.id]);

  return <Dialog open={open} onOpenChange={(value) => { if (!value) finish.current?.(false); }}>
    <DialogContent>
      <DialogTitle>{t("aiConsent.title")}</DialogTitle>
      <DialogDescription>
        {t("aiConsent.body")}
      </DialogDescription>
      <a href="/privacy" target="_blank" rel="noopener noreferrer" className="underline">{t("aiConsent.privacyPolicy")}</a>
      <div className="flex flex-wrap justify-end gap-2">
        <Button variant="outline" onClick={() => finish.current?.(false)}>{t("aiConsent.notNow")}</Button>
        <Button onClick={() => finish.current?.(true)}>{t("aiConsent.agree")}</Button>
      </div>
    </DialogContent>
  </Dialog>;
}
