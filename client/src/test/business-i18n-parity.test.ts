import { createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { AuthProvider } from "@/contexts/AuthContext";
import { LanguageProvider } from "@/contexts/LanguageContext";
import Login from "@/pages/auth/Login";
import {
  buildReportCsv,
  exportReportCsv,
  generateBusinessReportHtml,
  type BusinessReportData,
} from "@/lib/reportGenerator";

const workspaceSources = import.meta.glob<string>(
  [
    "../pages/business/**/*.{ts,tsx}",
    "../pages/auth/**/*.{ts,tsx}",
    "../pages/settings/**/*.{ts,tsx}",
    "../pages/admin/**/*.{ts,tsx}",
    "../pages/audit/**/*.{ts,tsx}",
    "../components/business/**/*.{ts,tsx}",
    "../components/onboarding/**/*.{ts,tsx}",
    "../components/assistant/**/*.{ts,tsx}",
    "../components/design-system/**/*.{ts,tsx}",
    "../components/ui/password-input.tsx",
    "../components/AccountSecurityDialog.tsx",
    "../components/DashboardLayout.tsx",
    "../lib/**/*.{ts,tsx}",
  ],
  { query: "?raw", import: "default", eager: true },
);

function readBlobText(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result ?? ""));
    reader.onerror = () => reject(reader.error ?? new Error("Failed to read Blob"));
    reader.readAsText(blob, "utf-8");
  });
}

const baseReportData: BusinessReportData = {
  companyName: "Atelier Tenvora",
  ownerName: "Owner Name",
  businessType: "Retail",
  currency: "EUR",
  period: "month",
  periodLabel: "2026-09",
  dateRangeLabel: "2026-09-01 – 2026-09-30",
  totalSales: 1200,
  salesCount: 2,
  totalCollected: 900,
  totalPurchases: 400,
  purchasesCount: 1,
  totalSupplierPaid: 300,
  totalExpenses: 150,
  expensesCount: 1,
  netProfit: 650,
  outstandingCustomers: 300,
  outstandingSuppliers: 100,
  sales: [
    {
      id: "sale-1",
      saleNumber: "S-101",
      customerId: "cust-1",
      customerName: "Elena",
      currency: "EUR",
      totalAmount: 1200,
      paidAmount: 900,
      outstandingBalance: 300,
      paymentStatus: "Partially paid",
      status: "Posted",
      soldAt: "2026-09-10T10:00:00Z",
      createdAt: "2026-09-10T10:00:00Z",
      items: [],
      payments: [],
    },
  ],
  expenses: [
    {
      id: "exp-1",
      category: "Rent",
      amount: 150,
      currency: "EUR",
      description: "Monthly rent",
      expenseDate: "2026-09-02T09:00:00Z",
      createdAt: "2026-09-02T09:00:00Z",
    },
  ],
  purchases: [
    {
      id: "pur-1",
      purchaseNumber: "P-201",
      supplierId: "sup-1",
      supplierName: "Global Goods",
      currency: "EUR",
      totalAmount: 400,
      paidAmount: 300,
      outstandingBalance: 100,
      paymentStatus: "Partially paid",
      status: "Posted",
      purchasedAt: "2026-09-05T08:00:00Z",
      createdAt: "2026-09-05T08:00:00Z",
      items: [],
      payments: [],
    },
  ],
};

describe("Workspace 7-language i18n parity", () => {
  it("contains zero inline `isVietnamese ?` ternaries across all workspace, auth, assistant, design-system, and lib files", () => {
    const entries = Object.entries(workspaceSources);
    expect(entries.length).toBeGreaterThanOrEqual(70);

    const matches: string[] = [];
    // Negative lookahead skips TypeScript optional property declarations (`isVietnamese?: boolean`).
    const ternaryPattern = /\bisVietnamese\s*\?(?!:)/g;

    for (const [relativePath, content] of entries) {
      const found = content.match(ternaryPattern);
      if (found && found.length > 0) {
        matches.push(`${relativePath} (${found.length})`);
      }
    }

    expect(matches).toEqual([]);
  });

  it("renders localized Spanish and German copy on Login without English fallback", () => {
    const renderLogin = (defaultLanguage: "es" | "de") =>
      render(
        createElement(
          MemoryRouter,
          null,
          createElement(
            AuthProvider,
            null,
            createElement(LanguageProvider, {
              defaultLanguage,
              children: createElement(Login),
            }),
          ),
        ),
      );

    const { unmount } = renderLogin("es");

    expect(screen.getByRole("heading", { name: "Bienvenido de nuevo" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Abrir mi cuaderno de negocio" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Welcome back" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Open my business notebook" })).not.toBeInTheDocument();
    unmount();

    renderLogin("de");

    expect(screen.getByRole("heading", { name: "Willkommen zurück" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Mein Geschäftsbuch öffnen" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Welcome back" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Open my business notebook" })).not.toBeInTheDocument();
  });

  it("renders localized Spanish HTML and CSV report headings without English fallback", async () => {
    const esData: BusinessReportData = { ...baseReportData, language: "es" };
    const html = generateBusinessReportHtml(esData);

    expect(html).toContain('<html lang="es">');
    expect(html).toContain("Estado del negocio");
    expect(html).toContain("1. Desglose de gastos operativos");
    expect(html).toContain("Propietario autorizado");
    expect(html).not.toContain("Business Statement");
    expect(html).not.toContain("Operating Expenses Breakdown");
    expect(html).not.toContain("Authorized Store Owner");

    const csv = buildReportCsv(esData);
    expect(csv).toContain("ESTADO DEL NEGOCIO TENVORA");
    expect(csv).toContain("RESUMEN FINANCIERO");
    expect(csv).toContain("REGISTRO DE VENTAS");
    expect(csv).not.toContain("TENVORA BUSINESS STATEMENT");
    expect(csv).not.toContain("FINANCIAL SUMMARY");
    expect(csv).not.toContain("SALES LEDGER");

    let capturedBlob: Blob | null = null;
    const originalCreateObjectURL = URL.createObjectURL;
    const originalRevokeObjectURL = URL.revokeObjectURL;
    URL.createObjectURL = vi.fn((blob: Blob) => {
      capturedBlob = blob;
      return "blob:test-es";
    });
    URL.revokeObjectURL = vi.fn();

    try {
      exportReportCsv(esData, "es-report.csv");
      expect(capturedBlob).not.toBeNull();
      const exportedText = await readBlobText(capturedBlob!);
      expect(exportedText).toContain("ESTADO DEL NEGOCIO TENVORA");
      expect(exportedText).toContain("RESUMEN FINANCIERO");
      expect(exportedText).toContain("REGISTRO DE VENTAS");
      expect(exportedText).not.toContain("TENVORA BUSINESS STATEMENT");
    } finally {
      URL.createObjectURL = originalCreateObjectURL;
      URL.revokeObjectURL = originalRevokeObjectURL;
    }
  });

  it("renders localized French HTML and CSV report headings without English fallback", async () => {
    const frData: BusinessReportData = { ...baseReportData, language: "fr" };
    const html = generateBusinessReportHtml(frData);

    expect(html).toContain('<html lang="fr">');
    expect(html).toContain("Bilan d&#039;activité");
    expect(html).toContain("1. Répartition des charges d&#039;exploitation");
    expect(html).toContain("Propriétaire autorisé");
    expect(html).not.toContain("Business Statement");
    expect(html).not.toContain("Operating Expenses Breakdown");
    expect(html).not.toContain("Authorized Store Owner");

    const csv = buildReportCsv(frData);
    expect(csv).toContain("BILAN D'ACTIVITÉ TENVORA");
    expect(csv).toContain("RÉSUMÉ FINANCIER");
    expect(csv).toContain("JOURNAL DES VENTES");
    expect(csv).not.toContain("TENVORA BUSINESS STATEMENT");
    expect(csv).not.toContain("FINANCIAL SUMMARY");
    expect(csv).not.toContain("SALES LEDGER");

    let capturedBlob: Blob | null = null;
    const originalCreateObjectURL = URL.createObjectURL;
    const originalRevokeObjectURL = URL.revokeObjectURL;
    URL.createObjectURL = vi.fn((blob: Blob) => {
      capturedBlob = blob;
      return "blob:test-fr";
    });
    URL.revokeObjectURL = vi.fn();

    try {
      exportReportCsv(frData, "fr-report.csv");
      expect(capturedBlob).not.toBeNull();
      const exportedText = await readBlobText(capturedBlob!);
      expect(exportedText).toContain("BILAN D'ACTIVITÉ TENVORA");
      expect(exportedText).toContain("RÉSUMÉ FINANCIER");
      expect(exportedText).toContain("JOURNAL DES VENTES");
      expect(exportedText).not.toContain("TENVORA BUSINESS STATEMENT");
    } finally {
      URL.createObjectURL = originalCreateObjectURL;
      URL.revokeObjectURL = originalRevokeObjectURL;
    }
  });
});
