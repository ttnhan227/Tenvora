import { useId, useState } from "react";
import { ArrowUpRight, ChevronDown, NotebookPen } from "lucide-react";
import { useLanguage } from "@/contexts/LanguageContext";

const PAGE_KEYS = new Set([
  "dashboard",
  "sales",
  "purchases",
  "expenses",
  "customers",
  "suppliers",
  "products",
]);

function pageKey(pathname: string) {
  if (pathname === "/dashboard") return "dashboard";
  return pathname.split("/").filter(Boolean)[0] ?? "";
}

export function ContextualAiBar({
  pathname,
  onPrompt,
}: {
  pathname: string;
  onPrompt: (prompt: string) => void;
}) {
  const { t } = useLanguage();
  const headingId = useId();
  const [mobileExpanded, setMobileExpanded] = useState(false);
  const key = pageKey(pathname);
  if (!PAGE_KEYS.has(key)) return null;

  const title = t(`contextualAi.${key}.title`);
  const description = t(`contextualAi.${key}.description`);
  const prompts = [
    t(`contextualAi.${key}.prompt1`),
    t(`contextualAi.${key}.prompt2`),
  ];

  return (
    <section
      aria-labelledby={headingId}
      className="relative mb-4 overflow-hidden rounded-lg border border-primary/25 bg-accent/35 p-3 md:mb-6 md:p-4 sm:p-5"
    >
      <div className="relative flex flex-col gap-3 md:gap-4 xl:flex-row xl:items-center xl:justify-between">
        <div className="flex min-w-0 flex-1 items-center justify-between gap-3 md:items-start">
          <div className="flex min-w-0 flex-1 items-center gap-2.5 md:items-start md:gap-3">
            <span
              aria-hidden="true"
              className="flex h-8 w-8 shrink-0 items-center justify-center rounded-md border border-primary/20 bg-card text-primary md:h-9 md:w-9"
            >
              <NotebookPen className="h-4 w-4" aria-hidden="true" />
            </span>
            <div className="min-w-0">
              <h2 id={headingId} className="truncate text-sm font-bold tracking-tight md:whitespace-normal">
                {title}
              </h2>
              <p className={`${mobileExpanded ? "block" : "hidden"} mt-0.5 max-w-2xl text-xs leading-relaxed text-muted-foreground md:block sm:text-sm`}>
                {description}
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={() => setMobileExpanded((prev) => !prev)}
            aria-expanded={mobileExpanded}
            className="friendly-focus inline-flex h-8 shrink-0 items-center gap-1 rounded-md border border-border/80 bg-card px-2 text-xs font-semibold text-muted-foreground hover:text-foreground md:hidden"
          >
            <span>{mobileExpanded ? t("Show less", "Less") : t("Show all", "Tips")}</span>
            <ChevronDown className={`h-3.5 w-3.5 transition-transform ${mobileExpanded ? "rotate-180" : ""}`} aria-hidden="true" />
          </button>
        </div>
        <div className={`${mobileExpanded ? "flex" : "hidden"} flex-wrap gap-2 md:flex xl:max-w-[48%] xl:justify-end`}>
          {prompts.map((prompt) => (
            <button
              key={prompt}
              type="button"
              onClick={() => onPrompt(prompt)}
              className="friendly-focus group inline-flex min-h-11 items-center gap-1.5 rounded-md border border-border bg-card px-3 py-2 text-left text-xs font-semibold text-foreground transition hover:border-primary/50 hover:bg-background"
            >
              <span>{prompt}</span>
              <ArrowUpRight
                aria-hidden="true"
                className="h-3.5 w-3.5 shrink-0 text-primary transition-transform group-hover:translate-x-0.5 group-hover:-translate-y-0.5"
              />
            </button>
          ))}
        </div>
      </div>
    </section>
  );
}
