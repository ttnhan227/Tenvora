import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { translationsMap } from "@/locales";
import ProductsPage from "@/pages/business/ProductsPage";
import CustomersPage from "@/pages/business/CustomersPage";
import { businessService } from "@/services/businessService";

vi.mock("@/components/DashboardLayout", () => ({
  DashboardLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

vi.mock("@/hooks/useBusinessPermissions", () => ({
  useBusinessPermissions: () => ({
    canManageRecords: true,
    canManageWorkspace: true,
    isReadOnly: false,
  }),
}));

describe("TEN-UX-012: Canonical Vietnamese Glossary, 7-Locale Parity, and Dead UI Removal", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.setItem("tenvora_lang", "vi");
  });

  it("contains zero banned developer/accounting jargon in Vietnamese catalog", () => {
    const bannedPatterns = [
      /\bFIFO\b/i,
      /append-only/i,
      /\(Voided\)/i,
      /Mật khẩu được băm/i,
      /Không gian làm việc/i,
      /Nhật ký kiểm toán/i,
      /Phát sinh nợ/i,
      /Hàng đợi duyệt/i,
    ];

    const values = Object.values(translationsMap.vi);
    for (const pattern of bannedPatterns) {
      const offenders = values.filter((value) => pattern.test(value));
      expect(offenders, `Found banned jargon matching ${pattern}`).toEqual([]);
    }
  });

  it("keeps all 7 Web locale catalogs in exact key parity", () => {
    const enKeys = Object.keys(translationsMap.en).sort();
    const catalogs = {
      vi: translationsMap.vi,
      es: translationsMap.es,
      fr: translationsMap.fr,
      de: translationsMap.de,
      "pt-BR": translationsMap["pt-BR"],
      id: translationsMap.id,
    };

    for (const [lang, catalog] of Object.entries(catalogs)) {
      expect(Object.keys(catalog).sort(), `Key mismatch in ${lang}`).toEqual(enKeys);
    }
  });

  it("removes dead bulk-select checkboxes from ProductsPage and CustomersPage", async () => {
    vi.spyOn(businessService, "getProductsPaged").mockResolvedValue({
      items: [
        {
          id: "prod-1",
          name: "Gạo ST25",
          unit: "kg",
          defaultPrice: 35000,
          costPrice: 25000,
          stockQuantity: 100,
          trackInventory: true,
          isActive: true,
          currency: "VND",
          createdAt: "2026-12-01T00:00:00Z",
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    vi.spyOn(businessService, "getProducts").mockResolvedValue([]);
    vi.spyOn(businessService, "getCustomersPaged").mockResolvedValue({
      items: [
        {
          id: "cust-1",
          name: "Chị Lan",
          phone: "0912345678",
          status: "Active",
          currency: "VND",
          totalSales: 500000,
          totalPaid: 200000,
          outstandingBalance: 300000,
          salesCount: 2,
          createdAt: "2026-12-01T00:00:00Z",
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
      totalOutstanding: 300000,
    });

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const { unmount } = render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>
          <LanguageProvider defaultLanguage="vi">
            <ProductsPage />
          </LanguageProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(await screen.findByText("Gạo ST25")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Select all on this page|Chọn tất cả/i })).not.toBeInTheDocument();
    unmount();

    render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>
          <LanguageProvider defaultLanguage="vi">
            <CustomersPage />
          </LanguageProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(await screen.findByText("Chị Lan")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Select Chị Lan|Chọn Chị Lan/i })).not.toBeInTheDocument();
  });
});
