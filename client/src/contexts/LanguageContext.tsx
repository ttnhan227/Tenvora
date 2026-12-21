import React, { createContext, useContext, useEffect, useState, useMemo, useCallback } from "react";
import { translationsMap, translate, type SupportedLanguage } from "@/locales";
import { formatMoney, resolveLocaleTag } from "@/lib/formatting";

export type Language = SupportedLanguage;

export interface AppLanguageInfo {
  code: Language;
  name: string;        // Native name
  englishName: string; // English name
  flag: string;        // Flag emoji
}

export const SUPPORTED_LANGUAGES: AppLanguageInfo[] = [
  { code: "en", name: "English", englishName: "English", flag: "🇬🇧" },
  { code: "vi", name: "Tiếng Việt", englishName: "Vietnamese", flag: "🇻🇳" },
  { code: "es", name: "Español", englishName: "Spanish", flag: "🇪🇸" },
  { code: "fr", name: "Français", englishName: "French", flag: "🇫🇷" },
  { code: "de", name: "Deutsch", englishName: "German", flag: "🇩🇪" },
  { code: "pt-BR", name: "Português (Brasil)", englishName: "Brazilian Portuguese", flag: "🇧🇷" },
  { code: "id", name: "Bahasa Indonesia", englishName: "Indonesian", flag: "🇮🇩" },
];

export interface FormatOptions {
  currency?: string;
  decimals?: number;
}

export interface LanguageContextType {
  language: Language;
  canChangeLanguage: boolean;
  setLanguage: (lang: Language) => void;
  isVietnamese: boolean;
  t: (key: string, paramsOrFallback?: Record<string, string | number> | string, fallback?: string) => string;
  formatCurrency: (amount: number, currency?: string) => string;
  formatNumber: (value: number, decimals?: number) => string;
  formatDate: (date: Date | string, options?: Intl.DateTimeFormatOptions) => string;
}

const LanguageContext = createContext<LanguageContextType | undefined>(undefined);

interface LanguageProviderProps {
  children: React.ReactNode;
  defaultLanguage?: Language;
  fixedLanguage?: Language;
}

export const LanguageProvider: React.FC<LanguageProviderProps> = ({ children, defaultLanguage, fixedLanguage }) => {
  const [preferredLanguage, setLanguageState] = useState<Language>(() => {
    try {
      const saved = localStorage.getItem("tenvora_lang") as Language | null;
      if (saved && saved in translationsMap) return saved;
      if (defaultLanguage && defaultLanguage in translationsMap) return defaultLanguage;
      return "en";
    } catch {
      return defaultLanguage || "en";
    }
  });

  const language: Language = fixedLanguage ?? preferredLanguage;

  const setLanguage = useCallback((lang: Language) => {
    if (fixedLanguage) return;
    if (!(lang in translationsMap)) return;
    setLanguageState(lang);
    try {
      localStorage.setItem("tenvora_lang", lang);
    } catch {
      // ignore
    }
  }, [fixedLanguage]);

  useEffect(() => {
    document.documentElement.lang = language;
  }, [language]);

  const t = useCallback((
    key: string,
    paramsOrFallback?: Record<string, string | number> | string,
    fallback?: string
  ): string => translate(language, key, paramsOrFallback, fallback), [language]);

  const formatCurrency = useCallback((amount: number, currency = "VND"): string => {
    return formatMoney(amount, currency, language);
  }, [language]);

  const formatNumber = useCallback((value: number, decimals?: number): string => {
    const localeTag = resolveLocaleTag(language);
    return new Intl.NumberFormat(localeTag, {
      minimumFractionDigits: decimals,
      maximumFractionDigits: decimals,
    }).format(value);
  }, [language]);

  const formatDate = useCallback((date: Date | string, options?: Intl.DateTimeFormatOptions): string => {
    const localeTag = resolveLocaleTag(language);
    const d = typeof date === "string" ? new Date(date) : date;
    const defaultOptions: Intl.DateTimeFormatOptions = options ?? {
      year: "numeric",
      month: "short",
      day: "numeric",
    };
    return new Intl.DateTimeFormat(localeTag, defaultOptions).format(d);
  }, [language]);

  const isVietnamese = language === "vi";

  const value = useMemo(
    () => ({
      language,
      canChangeLanguage: !fixedLanguage,
      setLanguage,
      isVietnamese,
      t,
      formatCurrency,
      formatNumber,
      formatDate,
    }),
    [language, isVietnamese, t, setLanguage, fixedLanguage, formatCurrency, formatNumber, formatDate]
  );

  return <LanguageContext.Provider value={value}>{children}</LanguageContext.Provider>;
};

const defaultLanguageContext: LanguageContextType = {
  language: "en",
  canChangeLanguage: true,
  setLanguage: () => {},
  isVietnamese: false,
  t: (key: string, paramsOrFallback?: Record<string, string | number> | string, fallback?: string) =>
    translate("en", key, paramsOrFallback, fallback),
  formatCurrency: (amount: number, currency = "VND") => `${amount.toLocaleString("en-US")} ${currency}`,
  formatNumber: (value: number) => value.toLocaleString("en-US"),
  formatDate: (date: Date | string) => new Date(date).toLocaleDateString("en-US"),
};

export const useLanguage = () => {
  const context = useContext(LanguageContext);
  return context ?? defaultLanguageContext;
};
