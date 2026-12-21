import { Button } from "@/components/ui/button";
import { useLanguage } from "@/contexts/LanguageContext";
import { apiError } from "@/services/businessService";

export function QueryErrorState({ error, onRetry, retrying = false }: { error: unknown; onRetry: () => void; retrying?: boolean }) {
  const { t } = useLanguage();
  return (
    <section role="alert" className="paper-card border-destructive/25 p-6">
      <h2 className="font-bold">{t("Could not load data")}</h2>
      <p className="mt-2 text-sm text-muted-foreground">{apiError(error, t("Check your internet connection and try again."))}</p>
      <Button className="mt-4" variant="outline" disabled={retrying} onClick={onRetry}>
        {retrying ? t("queryError.retrying") : t("common.retry")}
      </Button>
    </section>
  );
}
