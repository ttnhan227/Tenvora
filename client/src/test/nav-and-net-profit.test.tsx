import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { DashboardLayout } from "@/components/DashboardLayout";
import BusinessHome from "@/pages/business/BusinessHome";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { businessService } from "@/services/businessService";
import { captureService } from "@/services/captureService";

const mockAuth = {
  user: {
    id: "user-1",
    email: "owner@tenvora.test",
    fullName: "Cô Ba",
    role: "TenantAdmin",
    companyName: "Tiệm Hải Sản Cô Ba",
    preferredCurrency: "VND",
    businessType: "retail",
  },
  logout: vi.fn(),
};

vi.mock("@/contexts/AuthContext", () => ({
  useAuth: () => mockAuth,
  useOptionalAuth: () => mockAuth,
}));

vi.mock("@/components/business/AttentionFeed", () => ({
  AttentionFeed: () => <div data-testid="attention-feed" />,
}));

vi.mock("@/components/business/AiInsightCard", () => ({
  AiInsightCard: () => <div data-testid="ai-insight-card" />,
}));

describe("TEN-UX-011: Navigation simplification, AI decluttering, and Net Profit consistency", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.setItem("tenvora_lang", "vi");
    vi.spyOn(captureService, "getReviewQueue").mockResolvedValue({
      success: true,
      data: [],
    });
  });

  it("removes ContextualAiBar from DashboardLayout, provides header AI button, and puts Products in mobile bottom nav", () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={["/sales"]}>
          <LanguageProvider defaultLanguage="vi">
            <DashboardLayout>
              <div>Page content</div>
            </DashboardLayout>
          </LanguageProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(screen.queryByRole("complementary", { name: /AI đồng hành/i })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: /Trợ lý AI|AI Assistant/i })).toBeInTheDocument();

    const mobileNav = screen.getByRole("navigation", { name: "Mobile navigation" });
    const mobileLinks = Array.from(mobileNav.querySelectorAll("a")).map((a) => a.getAttribute("href"));
    expect(mobileLinks).toContain("/products");
    expect(mobileLinks).not.toContain("/settings");
  });

  it("aligns BusinessHome Net Profit formula to Doanh thu - Giá vốn - Chi phí and expands recent activity by default", async () => {
    vi.spyOn(businessService, "getDashboard").mockResolvedValue({
      currency: "VND",
      period: "today",
      todaySales: 500000,
      todayPayments: 500000,
      todayPurchases: 200000,
      todaySupplierPayments: 200000,
      todayExpenses: 50000,
      periodSales: 500000,
      periodPayments: 500000,
      periodPurchases: 200000,
      periodSupplierPayments: 200000,
      periodExpenses: 50000,
      periodCogs: 250000,
      periodNetProfit: 200000,
      outstandingCustomers: 0,
      outstandingSuppliers: 0,
      unpaidCustomers: [],
      unpaidSuppliers: [],
      recentActivity: [
        {
          id: "act-1",
          type: "Sale",
          title: "SALE-20261216-0001",
          detail: "Khách lẻ",
          amount: 500000,
          occurredAt: "2026-12-16T02:00:00Z",
        },
      ],
    });

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={["/dashboard"]}>
          <LanguageProvider defaultLanguage="vi">
            <BusinessHome />
          </LanguageProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(await screen.findByText("Doanh thu - Giá vốn - Chi phí")).toBeInTheDocument();
    expect(screen.getByText("SALE-20261216-0001")).toBeInTheDocument();
  });
});
