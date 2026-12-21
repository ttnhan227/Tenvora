import { enTranslations } from "./en";
import { viTranslations } from "./vi";
import { esTranslations } from "./es";
import { frTranslations } from "./fr";
import { deTranslations } from "./de";
import { pt_BRTranslations } from "./pt-BR";
import { idTranslations } from "./id";

export type SupportedLanguage = "en" | "vi" | "es" | "fr" | "de" | "pt-BR" | "id";

export const translationsMap: Record<SupportedLanguage, Record<string, string>> = {
  en: enTranslations,
  vi: viTranslations,
  es: esTranslations,
  fr: frTranslations,
  de: deTranslations,
  "pt-BR": pt_BRTranslations,
  id: idTranslations,
};

export function interpolate(template: string, params?: Record<string, string | number>): string {
  if (!params) return template;
  return template.replace(/\{(\w+)\}/g, (_, key) => {
    return key in params ? String(params[key]) : `{${key}}`;
  });
}

export function translate(
  language: SupportedLanguage,
  key: string,
  paramsOrFallback?: Record<string, string | number> | string,
  fallback?: string
): string {
  let params: Record<string, string | number> | undefined;
  let explicitFallback: string | undefined = fallback;

  if (typeof paramsOrFallback === "string") {
    explicitFallback = paramsOrFallback;
  } else if (typeof paramsOrFallback === "object" && paramsOrFallback !== null) {
    params = paramsOrFallback;
  }

  const dict = translationsMap[language] || translationsMap.en;
  if (key in dict) {
    return interpolate(dict[key], params);
  }

  if (language !== "en" && key in translationsMap.en) {
    return interpolate(translationsMap.en[key], params);
  }

  return interpolate(explicitFallback ?? key, params);
}

export {
  enTranslations,
  viTranslations,
  esTranslations,
  frTranslations,
  deTranslations,
  pt_BRTranslations,
  idTranslations,
};
