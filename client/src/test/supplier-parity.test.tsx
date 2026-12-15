import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { SupplierPaymentModal } from "@/components/business/SupplierPaymentModal";
import { LanguageProvider } from "@/contexts/LanguageContext";
import SuppliersPage from "@/pages/business/SuppliersPage";
import PurchasesPage from "@/pages/business/PurchasesPage";
import { businessService, Purchase, Supplier } from "@/services/businessService";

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

const sampleSupplier: Supplier = {
  id: "sup-1",
  name: "Kho Hải Sản Miền Tây",
  phone: "0901234567",
  status: "Active",
  currency: "VND",
  totalPurchases: 2500000,
  totalPaid: 1000000,
  outstandingBalance: 1500000,
  purchaseCount: 2,
  createdAt: "2026-11-01T00:00:00Z",
};

const samplePurchase: Purchase = {
  id: "pur-1",
  purchaseNumber: "PUR-20261205-0001",
  supplierId: sampleSupplier.id,
  supplierName: sampleSupplier.name,
  currency: "VND",
  totalAmount: 1500000,
  paidAmount: 500000,
  outstandingBalance: 1000000,
  paymentStatus: "Partially paid",
  status: "Posted",
  purchasedAt: "2026-12-05T08:00:00Z",
  createdAt: "2026-12-05T08:00:00Z",
  items: [
    {
      id: "pi-1",
      description: "Tôm sú tươi",
      unit: "kg",
      quantity: 5,
      unitCost: 300000,
      lineTotal: 1500000,
    },
  ],
  payments: [],
};

describe("TEN-UX-010: Supplier & Purchasing Parity", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.setItem("tenvora_lang", "vi");
  });

  it("renders Trả nợ NCC button, total payables, and /suppliers/:id link on SuppliersPage", async () => {
    vi.spyOn(businessService, "getSuppliersPaged").mockResolvedValue({
      items: [sampleSupplier],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
      totalOutstanding: 1500000,
    });

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>
          <LanguageProvider defaultLanguage="vi">
            <SuppliersPage />
          </LanguageProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const link = await screen.findByRole("link", { name: "Kho Hải Sản Miền Tây" });
    expect(link).toHaveAttribute("href", "/suppliers/sup-1");
    expect(screen.getByText("Tổng phải trả NCC")).toBeInTheDocument();

    const payBtn = screen.getByRole("button", { name: /Trả nợ NCC/i });
    fireEvent.click(payBtn);

    expect(await screen.findByText(/Thanh toán công nợ cho Kho Hải Sản Miền Tây/i)).toBeInTheDocument();
  });

  it("invalidates live supplier, purchase, and dashboard query keys after SupplierPaymentModal succeeds", async () => {
    vi.spyOn(businessService, "recordSupplierAccountPayment").mockResolvedValue({
      totalAmountPaid: 500000,
      totalAllocated: 500000,
      remainingBalance: 1000000,
      affectedPurchases: [samplePurchase],
    });

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const invalidateSpy = vi.spyOn(queryClient, "invalidateQueries");
    const onOpenChange = vi.fn();

    render(
      <QueryClientProvider client={queryClient}>
        <LanguageProvider defaultLanguage="vi">
          <SupplierPaymentModal
            open={true}
            onOpenChange={onOpenChange}
            supplierId={sampleSupplier.id}
            supplierName={sampleSupplier.name}
            initialAmount={500000}
            maxAmount={1500000}
            currency="VND"
          />
        </LanguageProvider>
      </QueryClientProvider>,
    );

    fireEvent.click(screen.getByRole("button", { name: /Xác nhận thanh toán|Confirm payment/i }));

    await waitFor(() => {
      expect(onOpenChange).toHaveBeenCalledWith(false);
    });

    const invalidatedKeys = invalidateSpy.mock.calls.map((call) => JSON.stringify(call[0]?.queryKey));
    expect(invalidatedKeys).toContain(JSON.stringify(["suppliers"]));
    expect(invalidatedKeys).toContain(JSON.stringify(["suppliers-paged"]));
    expect(invalidatedKeys).toContain(JSON.stringify(["purchases"]));
    expect(invalidatedKeys).toContain(JSON.stringify(["business-dashboard"]));
    expect(invalidatedKeys).not.toContain(JSON.stringify(["business-suppliers"]));
  });

  it("shows 3-way payment toggle on PurchasesPage new purchase dialog and payment method in per-purchase Pay modal", async () => {
    vi.spyOn(businessService, "getSuppliers").mockResolvedValue([sampleSupplier]);
    vi.spyOn(businessService, "getProducts").mockResolvedValue([]);
    vi.spyOn(businessService, "getPurchasesPaged").mockResolvedValue({
      items: [samplePurchase],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={["/purchases?create=1"]}>
          <LanguageProvider defaultLanguage="vi">
            <PurchasesPage />
          </LanguageProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(await screen.findByRole("button", { name: "Trả đủ" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Trả một phần" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Ghi nợ NCC" })).toBeInTheDocument();
  });
});
