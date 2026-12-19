import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { LanguageProvider } from "@/contexts/LanguageContext";
import * as AuthContextModule from "@/contexts/AuthContext";
import { businessService, Product } from "@/services/businessService";
import ProductsPage from "@/pages/business/ProductsPage";
import ReportsPage from "@/pages/business/ReportsPage";

vi.mock("@/components/DashboardLayout", () => ({
  DashboardLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

const drinkProduct: Product = {
  id: "prod-drink",
  name: "Trà xanh 0 độ",
  sku: "TX-01",
  category: "Đồ uống",
  unit: "chai",
  defaultPrice: 10000,
  costPrice: 7000,
  stockQuantity: 40,
  minStockLevel: 10,
  currency: "VND",
  isActive: true,
  trackInventory: true,
  createdAt: "2026-04-01T00:00:00Z",
};

function mockOwnerAuth() {
  vi.spyOn(AuthContextModule, "useAuth").mockReturnValue({
    user: {
      id: "u-1",
      email: "owner@tenvora.test",
      fullName: "Chủ cửa hàng",
      companyName: "Tạp Hóa Cô Ba",
      role: "TenantAdmin",
      preferredCurrency: "VND",
    },
    isAuthenticated: true,
    isLoading: false,
    login: vi.fn(),
    logout: vi.fn(),
    refreshUser: vi.fn(),
  } as unknown as ReturnType<typeof AuthContextModule.useAuth>);
}

function renderWithRoute(element: React.ReactNode, route: string, path: string) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <LanguageProvider>
        <MemoryRouter initialEntries={[route]}>
          <Routes>
            <Route path={path} element={element} />
          </Routes>
        </MemoryRouter>
      </LanguageProvider>
    </QueryClientProvider>,
  );
}

describe("TEN-UX-014: Product Categories & Custom Report Date Ranges", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.setItem("tenvora_lang", "vi");
    mockOwnerAuth();
  });

  it("renders category filter chips, displays category badge, and filters products by category", async () => {
    const pagedSpy = vi.spyOn(businessService, "getProductsPaged").mockResolvedValue({
      items: [drinkProduct],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    vi.spyOn(businessService, "getProducts").mockResolvedValue([drinkProduct]);
    vi.spyOn(businessService, "getProductCategories").mockResolvedValue(["Đồ uống", "Thực phẩm khô"]);
    const createSpy = vi.spyOn(businessService, "createProduct").mockResolvedValue(drinkProduct);

    renderWithRoute(<ProductsPage />, "/products", "/products");

    const allCatChip = await screen.findByRole("button", { name: "Tất cả danh mục" });
    expect(allCatChip).toBeInTheDocument();

    const drinkChip = screen.getByRole("button", { name: "Đồ uống" });
    fireEvent.click(drinkChip);

    await waitFor(() => {
      expect(pagedSpy).toHaveBeenCalledWith("", true, 1, 20, undefined, "Đồ uống");
    });

    // Category badge rendered inside product card
    const productHeading = await screen.findByText("Trà xanh 0 độ");
    const card = productHeading.closest("article");
    expect(card?.textContent).toContain("Đồ uống");

    // Create product dialog accepts optional Category field
    fireEvent.click(screen.getByRole("button", { name: /Thêm hàng hoá/i }));
    const dialog = await screen.findByRole("dialog");
    const nameInput = within(dialog).getByLabelText(/Tên hàng hoá/i);
    const categoryInput = within(dialog).getByLabelText(/Danh mục/i);
    const priceInput = within(dialog).getByLabelText(/Giá bán/i);
    fireEvent.change(nameInput, { target: { value: "Cà phê sữa lon" } });
    fireEvent.change(categoryInput, { target: { value: "Đồ uống" } });
    fireEvent.change(priceInput, { target: { value: "15000" } });
    fireEvent.click(within(dialog).getByRole("button", { name: /Lưu hàng hoá/i }));

    await waitFor(() => {
      expect(createSpy).toHaveBeenCalledWith(
        expect.objectContaining({
          name: "Cà phê sữa lon",
          category: "Đồ uống",
        }),
      );
    });
  });

  it("supports custom report date range, passes from/to to dashboard API, and validates from <= to", async () => {
    const dashSpy = vi.spyOn(businessService, "getDashboard").mockResolvedValue({
      currency: "VND",
      period: "custom",
      periodSales: 4500000,
      periodCogs: 2500000,
      periodPayments: 4000000,
      periodPurchases: 1000000,
      periodSupplierPayments: 1000000,
      periodExpenses: 500000,
      periodNetProfit: 1500000,
      todaySales: 0,
      todayPayments: 0,
      todayPurchases: 0,
      todaySupplierPayments: 0,
      todayExpenses: 0,
      outstandingCustomers: 500000,
      outstandingSuppliers: 0,
      unpaidCustomers: [],
      unpaidSuppliers: [],
      recentActivity: [],
    });
    vi.spyOn(businessService, "getSales").mockResolvedValue([]);
    vi.spyOn(businessService, "getBusinessExpenses").mockResolvedValue([]);
    vi.spyOn(businessService, "getPurchases").mockResolvedValue([]);
    vi.spyOn(businessService, "getDebtAgingReport").mockResolvedValue({
      currency: "VND",
      asOfUtc: "2026-04-15T00:00:00Z",
      totalReceivables: 0,
      totalOverdue: 0,
      buckets: [],
      topOverdueCustomers: [],
    });

    renderWithRoute(<ReportsPage />, "/reports", "/reports");

    const customPreset = await screen.findByRole("button", { name: "Tùy chọn ngày" });
    fireEvent.click(customPreset);

    const fromInput = await screen.findByLabelText("Từ ngày");
    const toInput = screen.getByLabelText("Đến ngày");

    fireEvent.change(fromInput, { target: { value: "2026-01-10" } });
    fireEvent.change(toInput, { target: { value: "2026-01-20" } });

    await waitFor(() => {
      expect(dashSpy).toHaveBeenCalledWith(
        "custom",
        "2026-01-10T00:00:00.000Z",
        "2026-01-20T23:59:59.000Z",
      );
    });

    // Invalid range (from > to) displays inline alert and disables CSV export
    fireEvent.change(fromInput, { target: { value: "2026-02-15" } });
    fireEvent.change(toInput, { target: { value: "2026-02-01" } });

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.",
    );
    expect(screen.getByRole("button", { name: /Xuất CSV/i })).toBeDisabled();
  });
});
