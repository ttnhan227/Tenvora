import { AiUiContext } from "@/services/aiService";
import { translate, type SupportedLanguage } from "@/locales";

export interface ContextualPrompt {
  id: string;
  label: string;
  prompt: string;
}

export function contextFromPath(pathname: string, search = ""): AiUiContext {
  const match = pathname.match(/^\/(customers|products|sales|suppliers|purchases)\/([0-9a-f-]{36})/i);
  const singular: Record<string, AiUiContext["entity"]> = {
    customers: "customer",
    products: "product",
    sales: "sale",
    suppliers: "supplier",
    purchases: "purchase",
  };
  const filters = Object.fromEntries(new URLSearchParams(search).entries());
  return {
    route: pathname,
    ...(match ? { entity: singular[match[1].toLowerCase()], entityId: match[2] } : {}),
    ...(Object.keys(filters).length > 0 ? { filters } : {}),
  };
}

function resolveContextLanguage(languageOrIsVietnamese: SupportedLanguage | boolean): SupportedLanguage {
  if (typeof languageOrIsVietnamese === "string") return languageOrIsVietnamese;
  if (languageOrIsVietnamese) return "vi";
  return "en";
}

export function getContextualPrompts(
  uiContext: AiUiContext,
  languageOrIsVietnamese: SupportedLanguage | boolean,
  t: (key: string, paramsOrFallback?: Record<string, string | number> | string, fallback?: string) => string
): ContextualPrompt[] {
  const lang = resolveContextLanguage(languageOrIsVietnamese);
  const tr = (key: string) => t(key, undefined, translate(lang, key));
  const route = uiContext.route ?? "";
  const entity = uiContext.entity;

  if (entity === "customer" && uiContext.entityId) {
    return [
      {
        id: "cust-remind-debt",
        label: tr("copilot.prompt.remind_debt"),
        prompt: tr("copilot.prompt.remind_debt.text"),
      },
      {
        id: "cust-new-sale",
        label: tr("copilot.prompt.new_sale_cust"),
        prompt: tr("copilot.prompt.new_sale_cust.text"),
      },
      {
        id: "cust-summary",
        label: tr("copilot.prompt.cust_summary"),
        prompt: tr("copilot.prompt.cust_summary.text"),
      },
    ];
  }

  if (route.startsWith("/customers")) {
    return [
      {
        id: "custs-overdue",
        label: tr("copilot.prompt.who_owes_30"),
        prompt: tr("copilot.prompt.who_owes_30.text"),
      },
      {
        id: "custs-top-debt",
        label: tr("copilot.prompt.top_debt"),
        prompt: tr("copilot.prompt.top_debt.text"),
      },
      {
        id: "custs-total-debt",
        label: tr("copilot.prompt.total_debt"),
        prompt: tr("copilot.prompt.total_debt.text"),
      },
    ];
  }

  if (entity === "product" && uiContext.entityId) {
    return [
      {
        id: "prod-restock",
        label: tr("copilot.prompt.restock_this"),
        prompt: tr("copilot.prompt.restock_this.text"),
      },
      {
        id: "prod-history",
        label: tr("copilot.prompt.prod_history"),
        prompt: tr("copilot.prompt.prod_history.text"),
      },
    ];
  }

  if (route.startsWith("/products")) {
    return [
      {
        id: "prods-low-stock",
        label: tr("copilot.prompt.restock_low"),
        prompt: tr("copilot.prompt.restock_low.text"),
      },
      {
        id: "prods-out-stock",
        label: tr("copilot.prompt.out_stock"),
        prompt: tr("copilot.prompt.out_stock.text"),
      },
      {
        id: "prods-fast-movers",
        label: tr("copilot.prompt.fast_movers"),
        prompt: tr("copilot.prompt.fast_movers.text"),
      },
    ];
  }

  if (route.startsWith("/purchases") || route.startsWith("/suppliers")) {
    return [
      {
        id: "supp-overdue-bills",
        label: tr("copilot.prompt.overdue_bills"),
        prompt: tr("copilot.prompt.overdue_bills.text"),
      },
      {
        id: "supp-pay-oldest",
        label: tr("copilot.prompt.pay_oldest_supp"),
        prompt: tr("copilot.prompt.pay_oldest_supp.text"),
      },
      {
        id: "supp-total-debt",
        label: tr("copilot.prompt.supp_debt"),
        prompt: tr("copilot.prompt.supp_debt.text"),
      },
    ];
  }

  if (route.startsWith("/expenses")) {
    return [
      {
        id: "exp-top",
        label: tr("copilot.prompt.exp_summary"),
        prompt: tr("copilot.prompt.exp_summary.text"),
      },
      {
        id: "exp-quick",
        label: tr("copilot.prompt.exp_quick"),
        prompt: tr("copilot.prompt.exp_quick.text"),
      },
    ];
  }

  if (route.startsWith("/sales")) {
    return [
      {
        id: "sales-today",
        label: tr("copilot.prompt.sales_today"),
        prompt: tr("copilot.prompt.sales_today.text"),
      },
      {
        id: "sales-unpaid",
        label: tr("copilot.prompt.sales_unpaid"),
        prompt: tr("copilot.prompt.sales_unpaid.text"),
      },
    ];
  }

  // Default / Dashboard
  return [
    {
      id: "def-sales-today",
      label: tr("copilot.prompt.sales_today"),
      prompt: tr("copilot.prompt.sales_today.text"),
    },
    {
      id: "def-restock-low",
      label: tr("copilot.prompt.restock_low"),
      prompt: tr("copilot.prompt.restock_low.text"),
    },
    {
      id: "def-who-owes",
      label: tr("copilot.prompt.who_owes_30"),
      prompt: tr("copilot.prompt.who_owes_30.text"),
    },
    {
      id: "def-overdue-bills",
      label: tr("copilot.prompt.overdue_bills"),
      prompt: tr("copilot.prompt.overdue_bills.text"),
    },
  ];
}
