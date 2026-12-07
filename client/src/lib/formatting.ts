export function resolveLocaleTag(lang?: string | null): string {
  switch ((lang || "").toLowerCase()) {
    case "vi":
    case "vi-vn":
      return "vi-VN";
    case "es":
    case "es-es":
      return "es-ES";
    case "fr":
    case "fr-fr":
      return "fr-FR";
    case "de":
    case "de-de":
      return "de-DE";
    case "pt-br":
      return "pt-BR";
    case "id":
    case "id-id":
      return "id-ID";
    case "en":
    case "en-us":
    default:
      return "en-US";
  }
}

export function getActiveLocaleTag(explicitLang?: string | null): string {
  if (explicitLang) return resolveLocaleTag(explicitLang);
  try {
    if (typeof document !== "undefined" && document.documentElement?.lang) {
      return resolveLocaleTag(document.documentElement.lang);
    }
    if (typeof localStorage !== "undefined") {
      const saved = localStorage.getItem("tenvora_lang");
      if (saved) return resolveLocaleTag(saved);
    }
  } catch {
    // ignore storage/DOM access errors in non-browser test environments
  }
  return "en-US";
}

export function isZeroDecimalCurrency(currency?: string | null): boolean {
  return (currency || "").trim().toUpperCase() === "VND";
}

export function formatMoney(
  amount: number = 0,
  currency: string = "VND",
  lang?: string | null,
): string {
  const code = (currency || "VND").trim().toUpperCase() || "VND";
  const safeAmount = Number.isFinite(amount) ? amount : 0;

  if (isZeroDecimalCurrency(code)) {
    const formatted = new Intl.NumberFormat("vi-VN", {
      maximumFractionDigits: 0,
    }).format(Math.round(safeAmount));
    return `${formatted} ₫`;
  }

  const localeTag = getActiveLocaleTag(lang);
  try {
    return new Intl.NumberFormat(localeTag, {
      style: "currency",
      currency: code,
      maximumFractionDigits: 2,
    }).format(safeAmount);
  } catch {
    return `${new Intl.NumberFormat(localeTag, { maximumFractionDigits: 2 }).format(safeAmount)} ${code}`;
  }
}

const GROUPED_DOT_THOUSANDS = /^[+-]?[1-9]\d{0,2}(\.\d{3})+$/;
const GROUPED_COMMA_THOUSANDS = /^[+-]?[1-9]\d{0,2}(,\d{3})+$/;

export function parseMoneyInput(
  raw: string,
  currency: string = "VND",
  lang?: string | null,
): number {
  let normalized = raw
    .replace(/[\s\u00a0\u202f₫đ]/g, "")
    .replace(/vnd/gi, "");
  if (!normalized) return 0;

  const isVnd = isZeroDecimalCurrency(currency);
  const localeTag = getActiveLocaleTag(lang);
  const commaIsDecimal =
    localeTag.startsWith("vi") ||
    localeTag.startsWith("es") ||
    localeTag.startsWith("fr") ||
    localeTag.startsWith("de") ||
    localeTag.startsWith("pt") ||
    localeTag.startsWith("id");

  if (normalized.includes(",") && normalized.includes(".")) {
    if (normalized.lastIndexOf(",") > normalized.lastIndexOf(".")) {
      normalized = normalized.replace(/\./g, "").replace(/,/g, ".");
    } else {
      normalized = normalized.replace(/,/g, "");
    }
  } else if (normalized.includes(".")) {
    const dotCount = (normalized.match(/\./g) || []).length;
    const treatAsThousands =
      dotCount > 1 || (isVnd && GROUPED_DOT_THOUSANDS.test(normalized));
    if (treatAsThousands) {
      normalized = normalized.replace(/\./g, "");
    }
  } else if (normalized.includes(",")) {
    const commaCount = (normalized.match(/,/g) || []).length;
    const treatAsThousands =
      commaCount > 1 ||
      isVnd ||
      !commaIsDecimal ||
      GROUPED_COMMA_THOUSANDS.test(normalized);
    normalized = normalized.replace(/,/g, treatAsThousands ? "" : ".");
  }

  const parsed = Number(normalized);
  if (!Number.isFinite(parsed)) return 0;
  return isVnd ? Math.round(parsed) : parsed;
}

export function formatEditableMoney(
  value: number | string | null | undefined,
  currency: string = "VND",
): string {
  if (value === null || value === undefined || value === "") return "";
  const numeric = typeof value === "number" ? value : parseMoneyInput(value, currency);
  if (!Number.isFinite(numeric)) return "";

  if (isZeroDecimalCurrency(currency)) {
    return new Intl.NumberFormat("vi-VN", {
      maximumFractionDigits: 0,
    }).format(Math.round(numeric));
  }

  return typeof value === "string" ? value : String(numeric);
}

export function formatAppDate(
  date: Date | string,
  options?: Intl.DateTimeFormatOptions,
  lang?: string | null,
): string {
  const d = typeof date === "string" ? new Date(date) : date;
  const localeTag = getActiveLocaleTag(lang);
  return d.toLocaleDateString(localeTag, options);
}

export function formatAppDateTime(
  date: Date | string,
  options?: Intl.DateTimeFormatOptions,
  lang?: string | null,
): string {
  const d = typeof date === "string" ? new Date(date) : date;
  const localeTag = getActiveLocaleTag(lang);
  return d.toLocaleString(localeTag, options);
}
