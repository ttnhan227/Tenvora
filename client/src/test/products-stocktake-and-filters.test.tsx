import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { LanguageProvider } from "@/contexts/LanguageContext";
import * as AuthContextModule from "@/contexts/AuthContext";
import { businessService, Product } from "@/services/businessService";
import ProductsPage from "@/pages/business/ProductsPage";

vi.mock("@/components/DashboardLayout", () => ({
  DashboardLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

const trackedProduct: Product = {
  id: "prod-1",
  name: "Tôm sú tươi",
  sku: "TOM-01",
  unit: "kg",
  defaultPrice: 300000,
  costPrice: 200000,
  stockQuantity: 20,
  minStockLevel: 5,
  currency: "VND",
  isActive: true,
  trackInventory: true,
  createdAt: "2026-04-01T00:00:00Z",
};

const serviceProduct: Product = {
  id: "prod-svc",
  name: "Phí giao hàng",
  sku: "SVC-01",
  unit: "chuyến",
  defaultPrice: 30000,
  costPrice: 0,
  stockQuantity: 0,
  minStockLevel: 0,
  currency: "VND",
  isActive: true,
  trackInventory: false,
  createdAt: "2026-04-01T00:00:00Z",
};

function renderProducts(route: string) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <LanguageProvider>
        <MemoryRouter initialEntries={[route]}>
          <Routes>
            <Route path="/products" element={<ProductsPage />} />
          </Routes>
        </MemoryRouter>
      </LanguageProvider>
    </QueryClientProvider>,
  );
}

describe("ProductsPage stock filters, targetQuantity & non-tracked services (TEN-UX-007)", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.setItem("tenvora_lang", "vi");
    vi.spyOn(AuthContextModule, "useAuth").mockReturnValue({
      user: {
        id: "u-1",
        email: "owner@tenvora.test",
        fullName: "Chủ cửa hàng",
        companyName: "Hải Sản Cô Ba",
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

  it("reads ?stock=low_stock deep link, hides Out of stock for services, and submits targetQuantity", async () => {
    const pagedSpy = vi.spyOn(businessService, "getProductsPaged").mockResolvedValue({
      items: [trackedProduct, serviceProduct],
      totalCount: 2,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    vi.spyOn(businessService, "getProducts").mockResolvedValue([trackedProduct, serviceProduct]);
    const adjustSpy = vi.spyOn(businessService, "createStockAdjustment").mockResolvedValue({
      id: "adj-1",
      productId: trackedProduct.id,
      productName: trackedProduct.name,
      quantityBefore: 20,
      adjustmentQuantity: -2,
      quantityAfter: 18,
      reason: "Physical Count Correction",
      adjustedAt: "2026-04-02T00:00:00Z",
    });

    renderProducts("/products?stock=low_stock");

    await waitFor(() => {
      expect(pagedSpy).toHaveBeenCalledWith("", true, 1, 20, "low_stock");
    });

    // Non-tracked service card must never show "Hết hàng" / "Out of stock" badge
    const serviceHeading = await screen.findByText("Phí giao hàng");
    const serviceCard = serviceHeading.closest("article")!;
    expect(within(serviceCard).queryByText(/^(Hết hàng|Out of stock)$/)).not.toBeInTheDocument();
    expect(within(serviceCard).getByText(/(Không theo dõi kho|Not tracked)/i)).toBeInTheDocument();

    // Open stock adjustment modal on tracked product
    fireEvent.click(screen.getByRole("button", { name: /(Điều chỉnh tồn kho|Adjust stock) Tôm sú tươi/i }));
    const actualInput = await screen.findByLabelText(/(Số lượng thực tế sau kiểm đếm|Actual physical count)/i);
    fireEvent.change(actualInput, { target: { value: "18" } });
    fireEvent.click(screen.getByRole("button", { name: /(Lưu điều chỉnh|Save Adjustment)/i }));

    await waitFor(() => {
      expect(adjustSpy).toHaveBeenCalledWith(
        expect.objectContaining({
          productId: "prod-1",
          adjustmentQuantity: 0,
          targetQuantity: 18,
        }),
      );
    });
  });
});
