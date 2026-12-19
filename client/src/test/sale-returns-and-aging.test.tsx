import { describe, it, expect, vi, beforeEach } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { SaleReturnModal } from "@/components/business/SaleReturnModal";
import ReportsPage from "@/pages/business/ReportsPage";
import { businessService, Sale } from "@/services/businessService";

const mockUser = {
  id: "u1",
  email: "coba@example.com",
  fullName: "Cô Ba",
  companyName: "Hải Sản Cô Ba",
  role: "Owner",
  businessType: "retail",
  preferredCurrency: "VND",
  emailVerified: true,
  onboardingCompleted: true,
};

vi.mock("@/contexts/AuthContext", () => ({
  useAuth: () => ({
    user: mockUser,
    isLoading: false,
    isAuthenticated: true,
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn(),
    refreshUser: vi.fn(),
    setUser: vi.fn(),
  }),
  useOptionalAuth: () => ({
    user: mockUser,
    isLoading: false,
    isAuthenticated: true,
  }),
}));

vi.mock("@/services/businessService", async () => {
  const actual = await vi.importActual<typeof import("@/services/businessService")>("@/services/businessService");
  return {
    ...actual,
    businessService: {
      ...actual.businessService,
      createSaleReturn: vi.fn(),
      getDashboard: vi.fn(),
      getSales: vi.fn(),
      getBusinessExpenses: vi.fn(),
      getPurchases: vi.fn(),
      getDebtAgingReport: vi.fn(),
    },
  };
});

function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });
}

function renderWithProviders(ui: React.ReactElement, lang: "vi" | "en" = "vi") {
  const queryClient = createQueryClient();
  return render(
    <QueryClientProvider client={queryClient}>
      <LanguageProvider defaultLanguage={lang}>
        <MemoryRouter>{ui}</MemoryRouter>
      </LanguageProvider>
    </QueryClientProvider>,
  );
}

describe("TEN-UX-013: Partial Sales Returns & Debt Aging", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("renders SaleReturnModal in Vietnamese with pre-checked restock toggle and submits partial return", async () => {
    const sale: Sale = {
      id: "sale-1",
      saleNumber: "SAL-001",
      customerId: "cust-1",
      customerName: "Chị Lan",
      soldAt: "2026-12-10T10:00:00Z",
      createdAt: "2026-12-10T10:00:00Z",
      dueDate: "2026-12-20T23:59:59Z",
      currency: "VND",
      discountAmount: 20000,
      returnedAmount: 0,
      totalAmount: 540000,
      paidAmount: 200000,
      outstandingBalance: 340000,
      paymentStatus: "Partially paid",
      status: "Posted",
      items: [
        {
          id: "item-1",
          productId: "prod-1",
          productName: "Mực ống tươi",
          unit: "kg",
          quantity: 2,
          unitPrice: 280000,
          lineTotal: 560000,
        },
      ],
      payments: [],
      returns: [],
    };

    vi.mocked(businessService.createSaleReturn).mockResolvedValueOnce({
      id: "ret-1",
      saleId: "sale-1",
      customerId: "cust-1",
      returnNumber: "RET-001",
      returnDate: "2026-12-16T08:00:00Z",
      createdAtUtc: "2026-12-16T08:00:00Z",
      totalReturnAmount: 280000,
      restockInventory: true,
      reason: "Hàng bị dập",
      items: [
        {
          id: "ri-1",
          saleItemId: "item-1",
          productId: "prod-1",
          productName: "Mực ống tươi",
          unit: "kg",
          quantity: 1,
          unitPrice: 280000,
          lineTotal: 280000,
        },
      ],
    });

    const onOpenChange = vi.fn();
    renderWithProviders(
      <SaleReturnModal open={true} onOpenChange={onOpenChange} sale={sale} />,
      "vi",
    );

    expect(screen.getByText(/Trả hàng · SAL-001/i)).toBeInTheDocument();
    const restockCheckbox = screen.getByRole("checkbox", { name: /Cộng lại vào tồn kho/i });
    expect(restockCheckbox).toBeChecked();

    const qtyInput = screen.getByLabelText("Mực ống tươi");
    fireEvent.change(qtyInput, { target: { value: "1" } });

    const reasonInput = screen.getByLabelText(/Lý do trả hàng/i);
    fireEvent.change(reasonInput, { target: { value: "Hàng bị dập" } });

    const submitBtn = screen.getByRole("button", { name: /Xác nhận trả hàng/i });
    fireEvent.click(submitBtn);

    await waitFor(() => {
      expect(businessService.createSaleReturn).toHaveBeenCalledWith(
        "sale-1",
        expect.objectContaining({
          restockInventory: true,
          reason: "Hàng bị dập",
          items: [{ saleItemId: "item-1", quantity: 1 }],
        }),
      );
    });
  });

  it("renders Debt Aging 30/60/90-day buckets on ReportsPage", async () => {
    vi.mocked(businessService.getDashboard).mockResolvedValueOnce({
      currency: "VND",
      periodSales: 1000000,
      periodPayments: 400000,
      periodExpenses: 100000,
      periodPurchases: 500000,
      periodSupplierPayments: 500000,
      periodCogs: 400000,
      periodNetProfit: 500000,
      outstandingCustomers: 600000,
      outstandingSuppliers: 0,
      unpaidCustomers: [],
      unpaidSuppliers: [],
      recentActivity: [],
    } as never);
    vi.mocked(businessService.getSales).mockResolvedValueOnce([]);
    vi.mocked(businessService.getBusinessExpenses).mockResolvedValueOnce([]);
    vi.mocked(businessService.getPurchases).mockResolvedValueOnce([]);
    vi.mocked(businessService.getDebtAgingReport).mockResolvedValueOnce({
      asOfUtc: "2026-12-16T08:00:00Z",
      currency: "VND",
      totalReceivables: 600000,
      totalOverdue: 400000,
      buckets: [
        { key: "current", label: "Current", amount: 200000, invoiceCount: 1 },
        { key: "1_30", label: "1-30 days", amount: 150000, invoiceCount: 1 },
        { key: "31_60", label: "31-60 days", amount: 250000, invoiceCount: 1 },
        { key: "61_90", label: "61-90 days", amount: 0, invoiceCount: 0 },
        { key: "over_90", label: "Over 90 days", amount: 0, invoiceCount: 0 },
      ],
      topOverdueCustomers: [
        {
          customerId: "cust-2",
          customerName: "Anh Hùng",
          totalBalance: 400000,
          overdueAmount: 400000,
          maxDaysOverdue: 45,
          openInvoiceCount: 2,
        },
      ],
    });

    renderWithProviders(<ReportsPage />, "vi");

    expect(await screen.findByText("Tuổi nợ khách hàng")).toBeInTheDocument();
    expect(screen.getByText("Chưa quá hạn")).toBeInTheDocument();
    expect(screen.getByText("1-30 ngày")).toBeInTheDocument();
    expect(screen.getByText("31-60 ngày")).toBeInTheDocument();
    expect(screen.getByText("61-90 ngày")).toBeInTheDocument();
    expect(screen.getByText("Trên 90 ngày")).toBeInTheDocument();
    expect(screen.getByText("Anh Hùng")).toBeInTheDocument();
    expect(screen.getByText(/45 ngày quá hạn/i)).toBeInTheDocument();
  });
});
