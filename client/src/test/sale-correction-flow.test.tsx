import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { LanguageProvider } from "@/contexts/LanguageContext";
import * as AuthContextModule from "@/contexts/AuthContext";
import { businessService, BusinessCustomer, Product, Sale } from "@/services/businessService";
import SalesPage from "@/pages/business/SalesPage";

vi.mock("@/components/DashboardLayout", () => ({
  DashboardLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

const customer: BusinessCustomer = {
  id: "cust-1",
  name: "Chị Lan",
  phone: "0912345678",
  status: "Active",
  currency: "VND",
  totalSales: 600000,
  totalPaid: 600000,
  outstandingBalance: 0,
  salesCount: 1,
  createdAt: "2026-04-01T00:00:00Z",
};

const product: Product = {
  id: "prod-1",
  name: "Tôm sú",
  sku: "TOM-01",
  unit: "kg",
  defaultPrice: 300000,
  costPrice: 200000,
  stockQuantity: 10,
  minStockLevel: 2,
  currency: "VND",
  isActive: true,
  trackInventory: true,
  createdAt: "2026-04-01T00:00:00Z",
};

const postedSale: Sale = {
  id: "sale-1",
  saleNumber: "SALE-20260401-0001",
  customerId: customer.id,
  customerName: customer.name,
  currency: "VND",
  totalAmount: 600000,
  paidAmount: 600000,
  outstandingBalance: 0,
  paymentStatus: "Paid",
  status: "Posted",
  notes: "Ghi nhầm 2kg",
  soldAt: "2026-04-01T09:00:00Z",
  createdAt: "2026-04-01T09:00:00Z",
  items: [
    {
      id: "item-1",
      productId: product.id,
      productName: product.name,
      unit: product.unit,
      quantity: 2,
      unitPrice: 300000,
      lineTotal: 600000,
    },
  ],
  payments: [
    {
      id: "pay-1",
      saleId: "sale-1",
      saleNumber: "SALE-20260401-0001",
      customerId: customer.id,
      amount: 600000,
      currency: "VND",
      method: "Cash",
      paidAt: "2026-04-01T09:00:00Z",
      isReversed: false,
    },
  ],
};

function renderSales() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <LanguageProvider>
        <MemoryRouter initialEntries={["/sales"]}>
          <Routes>
            <Route path="/sales" element={<SalesPage />} />
          </Routes>
        </MemoryRouter>
      </LanguageProvider>
    </QueryClientProvider>,
  );
}

describe("Web Sửa đơn (Edit / Correct) sale workflow (TEN-UX-006)", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.setItem("tenvora_lang", "vi");
    vi.spyOn(AuthContextModule, "useOptionalAuth").mockReturnValue({
      user: {
        id: "u-1",
        email: "owner@tenvora.test",
        fullName: "Chủ cửa hàng",
        companyName: "Vựa Hải Sản Cô Ba",
        role: "TenantAdmin",
        preferredCurrency: "VND",
      },
      isAuthenticated: true,
      isLoading: false,
      login: vi.fn(),
      logout: vi.fn(),
      refreshUser: vi.fn(),
    } as unknown as ReturnType<typeof AuthContextModule.useOptionalAuth>);
    vi.spyOn(AuthContextModule, "useAuth").mockReturnValue({
      user: {
        id: "u-1",
        email: "owner@tenvora.test",
        fullName: "Chủ cửa hàng",
        companyName: "Vựa Hải Sản Cô Ba",
        role: "TenantAdmin",
        preferredCurrency: "VND",
      },
      isAuthenticated: true,
      isLoading: false,
      login: vi.fn(),
      logout: vi.fn(),
      refreshUser: vi.fn(),
    } as unknown as ReturnType<typeof AuthContextModule.useAuth>);
  });

  it("opens prefilled correction modal on Sửa đơn and submits to businessService.correctSale", async () => {
    vi.spyOn(businessService, "getSalesPaged").mockResolvedValue({
      items: [postedSale],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    vi.spyOn(businessService, "getCustomers").mockResolvedValue([customer]);
    vi.spyOn(businessService, "getProducts").mockResolvedValue([product]);
    const correctSpy = vi.spyOn(businessService, "correctSale").mockResolvedValue({
      ...postedSale,
      id: "sale-2",
      saleNumber: "SALE-20260401-0002",
      replacesSaleId: postedSale.id,
    });

    renderSales();

    const editBtn = await screen.findByRole("button", { name: /(Sửa đơn|Edit \/ Correct)/i }, { timeout: 5000 });
    fireEvent.click(editBtn);

    expect(await screen.findByRole("heading", { name: /(Sửa đơn|Edit \/ Correct) · SALE-20260401-0001/i }, { timeout: 5000 })).toBeInTheDocument();
    expect(screen.getByText(/(lịch sử kiểm toán|audit history)/i)).toBeInTheDocument();

    const submitBtn = screen.getByRole("button", { name: /(Lưu đơn bán|Save sale|Ghi đơn bán)/i });
    fireEvent.click(submitBtn);

    await waitFor(() => {
      expect(correctSpy).toHaveBeenCalledWith(
        "sale-1",
        expect.objectContaining({
          customerId: "cust-1",
          items: [expect.objectContaining({ productId: "prod-1", quantity: 2, unitPrice: 300000 })],
        }),
      );
    });
  });
});
