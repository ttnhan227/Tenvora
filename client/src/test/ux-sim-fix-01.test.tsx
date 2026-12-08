import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { DashboardLayout } from "@/components/DashboardLayout";
import { LanguageProvider } from "@/contexts/LanguageContext";
import * as AuthContextModule from "@/contexts/AuthContext";
import { businessService, BusinessCustomer, Product } from "@/services/businessService";
import ProductsPage from "@/pages/business/ProductsPage";
import SalesPage from "@/pages/business/SalesPage";

function setViewportMatch(desktop: boolean) {
  Object.defineProperty(window, "matchMedia", {
    writable: true,
    value: (query: string) => ({
      matches: query === "(min-width: 768px)" ? desktop : false,
      media: query,
      onchange: null,
      addListener: () => {},
      removeListener: () => {},
      addEventListener: () => {},
      removeEventListener: () => {},
      dispatchEvent: () => true,
    }),
  });
}

const mockUser = {
  id: "u-1",
  email: "owner@tenvora.test",
  fullName: "Chủ cửa hàng",
  companyName: "Tiệm Tạp Hoá Cô Ba",
  role: "TenantAdmin",
  preferredCurrency: "VND",
  onboardingCompleted: true,
};

const noCostProduct: Product = {
  id: "prod-nocost",
  name: "Nước suối chai 500ml",
  sku: "NS-500",
  unit: "chai",
  defaultPrice: 10000,
  costPrice: 0,
  stockQuantity: 24,
  minStockLevel: 5,
  currency: "VND",
  isActive: true,
  trackInventory: true,
  createdAt: "2026-04-01T00:00:00Z",
};

const sampleCustomer: BusinessCustomer = {
  id: "cust-1",
  name: "Anh Minh",
  phone: "0909123456",
  status: "Active",
  currency: "VND",
  totalSales: 0,
  totalPaid: 0,
  outstandingBalance: 0,
  salesCount: 0,
  createdAt: "2026-04-01T00:00:00Z",
};

describe("TEN-UX-SIM-FIX-01 regressions", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.setItem("tenvora_lang", "vi");
    const authValue = {
      user: mockUser,
      isAuthenticated: true,
      isLoading: false,
      login: vi.fn(),
      logout: vi.fn(),
      refreshUser: vi.fn(),
    } as unknown as ReturnType<typeof AuthContextModule.useAuth>;
    vi.spyOn(AuthContextModule, "useAuth").mockReturnValue(authValue);
    vi.spyOn(AuthContextModule, "useOptionalAuth").mockReturnValue(authValue);
  });

  afterEach(() => {
    setViewportMatch(true);
  });

  it("keeps mobile sidebar drawer closed and hidden by default on <768px viewports and avoids duplicate + in topbar", () => {
    setViewportMatch(false);
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={["/dashboard"]}>
          <LanguageProvider defaultLanguage="vi">
            <DashboardLayout>
              <p>Nội dung chính</p>
            </DashboardLayout>
          </LanguageProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const sidebar = document.getElementById("workspace-sidebar") as HTMLElement;
    expect(sidebar).toHaveAttribute("aria-hidden", "true");
    expect(sidebar.inert).toBe(true);
    expect(sidebar.className).toContain("-translate-x-full");
    expect(sidebar.className).toContain("invisible");
    expect(sidebar.className).toContain("pointer-events-none");

    const openBtn = screen.getByRole("button", { name: "Open navigation" });
    expect(openBtn).toHaveAttribute("aria-expanded", "false");

    const newSaleLink = screen.getByRole("link", { name: "Bán hàng" });
    expect(newSaleLink.textContent?.trim()).toBe("Bán hàng");
  });

  it("shows 'Chưa nhập giá vốn' instead of +100% when product costPrice is 0 and defaults unit to 'cái' in Vietnamese", async () => {
    setViewportMatch(true);
    vi.spyOn(businessService, "getProductsPaged").mockResolvedValue({
      items: [noCostProduct],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    vi.spyOn(businessService, "getProducts").mockResolvedValue([noCostProduct]);

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <LanguageProvider defaultLanguage="vi">
          <MemoryRouter initialEntries={["/products"]}>
            <Routes>
              <Route path="/products" element={<ProductsPage />} />
            </Routes>
          </MemoryRouter>
        </LanguageProvider>
      </QueryClientProvider>,
    );

    const heading = await screen.findByText("Nước suối chai 500ml");
    const card = heading.closest("article")!;
    expect(within(card).getByText("Chưa nhập giá vốn")).toBeInTheDocument();
    expect(within(card).queryByText(/\+100%/)).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: /Thêm hàng hoá/i }));
    const unitInput = await screen.findByLabelText(/Đơn vị tính/i);
    expect(unitInput).toHaveValue("cái");
  });

  it("distinguishes walk-in toggle state and shows inline validation feedback near submit in SalesPage", async () => {
    setViewportMatch(true);
    vi.spyOn(businessService, "getCustomers").mockResolvedValue([sampleCustomer]);
    vi.spyOn(businessService, "getProducts").mockResolvedValue([noCostProduct]);
    vi.spyOn(businessService, "getSalesPaged").mockResolvedValue({
      items: [],
      totalCount: 0,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <LanguageProvider defaultLanguage="vi">
          <MemoryRouter initialEntries={["/sales?create=1"]}>
            <Routes>
              <Route path="/sales" element={<SalesPage />} />
            </Routes>
          </MemoryRouter>
        </LanguageProvider>
      </QueryClientProvider>,
    );

    const walkInButton = await screen.findByRole("button", { name: /Khách lẻ \(Bán nhanh\)/i });
    expect(walkInButton).toHaveAttribute("aria-pressed", "false");

    const submitButton = screen.getByRole("button", { name: /Lưu đơn bán/i });
    fireEvent.click(submitButton);

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Hãy chọn khách hàng và hàng hoá cho từng dòng.");

    fireEvent.click(walkInButton);
    expect(walkInButton).toHaveAttribute("aria-pressed", "true");
    await waitFor(() => {
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    fireEvent.click(submitButton);
    const productAlert = await screen.findByRole("alert");
    expect(productAlert).toHaveTextContent("Hãy chọn hàng hoá cho từng dòng.");
  });
});
