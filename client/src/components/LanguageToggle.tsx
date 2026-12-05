import { useEffect, useRef, useState } from "react";
import { Check, ChevronDown } from "lucide-react";
import { SUPPORTED_LANGUAGES, useLanguage, type Language } from "@/contexts/LanguageContext";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";

interface LanguageToggleProps {
  className?: string;
  variant?: "ghost" | "outline" | "default";
  size?: "default" | "sm" | "lg" | "icon";
  showLabel?: boolean;
  compactBelowDesktop?: boolean;
}

const LANGUAGE_BADGE_LABELS: Record<Language, string> = {
  en: "EN",
  vi: "VI",
  es: "ES",
  fr: "FR",
  de: "DE",
  "pt-BR": "PT-BR",
  id: "ID",
};

export function LanguageToggle({
  className,
  variant = "ghost",
  size = "sm",
  showLabel = true,
  compactBelowDesktop = false,
}: LanguageToggleProps) {
  const { language, setLanguage, canChangeLanguage } = useLanguage();
  const [open, setOpen] = useState(false);
  const containerRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return;

    const handlePointerDown = (event: MouseEvent) => {
      if (!containerRef.current?.contains(event.target as Node)) {
        setOpen(false);
      }
    };

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        setOpen(false);
      }
    };

    document.addEventListener("mousedown", handlePointerDown);
    document.addEventListener("keydown", handleKeyDown);
    return () => {
      document.removeEventListener("mousedown", handlePointerDown);
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [open]);

  if (!canChangeLanguage) return null;

  const activeLanguage =
    SUPPORTED_LANGUAGES.find((item) => item.code === language) ?? SUPPORTED_LANGUAGES[0];
  const activeCode = LANGUAGE_BADGE_LABELS[activeLanguage.code] ?? activeLanguage.code.toUpperCase();

  return (
    <div ref={containerRef} className="relative inline-flex">
      <Button
        type="button"
        variant={variant}
        size={size}
        onClick={() => setOpen((prev) => !prev)}
        aria-haspopup="menu"
        aria-expanded={open}
        title={`${activeLanguage.name} (${activeCode})`}
        aria-label={`Change language (${activeCode})`}
        className={cn(
          "friendly-focus items-center gap-1.5 font-bold rounded-xl transition-all",
          compactBelowDesktop && "min-h-11 min-w-11",
          className
        )}
      >
        <span className="text-base leading-none" role="img" aria-hidden="true">
          {activeLanguage.flag}
        </span>
        {showLabel && (
          <span className={cn("text-xs uppercase tracking-wide", compactBelowDesktop && "hidden xl:inline")}>
            {activeCode}
          </span>
        )}
        <ChevronDown
          className={cn(
            "h-3.5 w-3.5 text-muted-foreground transition-transform",
            open && "rotate-180",
            compactBelowDesktop && "hidden xl:inline-block"
          )}
          aria-hidden="true"
        />
      </Button>

      {open && (
        <div
          role="menu"
          aria-label="Select language"
          className="absolute right-0 top-full z-50 mt-1.5 w-56 rounded-xl border border-border bg-popover p-1.5 text-popover-foreground shadow-lg"
        >
          {SUPPORTED_LANGUAGES.map((item) => {
            const isSelected = item.code === language;
            const badge = LANGUAGE_BADGE_LABELS[item.code] ?? item.code.toUpperCase();
            return (
              <button
                key={item.code}
                type="button"
                role="menuitemradio"
                aria-checked={isSelected}
                onClick={() => {
                  setLanguage(item.code);
                  setOpen(false);
                }}
                className={cn(
                  "friendly-focus flex w-full items-center gap-2.5 rounded-lg px-2.5 py-2 text-left text-xs transition-colors",
                  isSelected
                    ? "bg-accent font-bold text-primary"
                    : "text-popover-foreground hover:bg-secondary"
                )}
              >
                <span className="text-base leading-none" role="img" aria-hidden="true">
                  {item.flag}
                </span>
                <span className="min-w-0 flex-1 truncate">{item.name}</span>
                <span className="font-mono text-[10px] font-semibold uppercase text-muted-foreground">
                  {badge}
                </span>
                {isSelected && <Check className="h-3.5 w-3.5 shrink-0 text-primary" aria-hidden="true" />}
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}
