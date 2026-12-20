import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import ReportsPage from "@/pages/business/ReportsPage";
import ProductsPage from "@/pages/business/ProductsPage";
import CustomersPage from "@/pages/business/CustomersPage";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { businessService, Product, BusinessCustomer } from "@/services/businessService";

const mockAuthValue = {
  user: {
    id: "u1",
    tenantId: "t1",
    email: "owner@example.test",
    role: "TenantAdmin",
    companyName: "Tenvora Store",
    preferredCurrency: "VND",
  },
  isAuthenticated: true,
  isLoading: false,
};

vi.mock("@/contexts/AuthContext", () => ({
  useAuth: () => mockAuthValue,
  useOptionalAuth: () => mockAuthValue,
  AuthProvider: ({ children }: { children: React.ReactNode }) => children,
}));

function renderWithProviders(ui: React.ReactElement) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={queryClient}>
      <LanguageProvider>
        <MemoryRouter>{ui}</MemoryRouter>
      </LanguageProvider>
    </QueryClientProvider>
  );
}

describe("Optimistic concurrency wiring and valuation reporting", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    localStorage.setItem("tenvora_lang", "en");
  });

  it("renders Gross Profit and Inventory Valuation on ReportsPage", async () => {
    vi.spyOn(businessService, "getDashboard").mockResolvedValue({
      currency: "VND",
      period: "month",
      periodSales: 1000000,
      periodCogs: 400000,
      periodGrossProfit: 600000,
      inventoryValuation: 2500000,
      periodPayments: 1000000,
      periodPurchases: 500000,
      periodSupplierPayments: 500000,
      periodExpenses: 100000,
      periodNetProfit: 500000,
      todaySales: 0,
      todayPayments: 0,
      todayPurchases: 0,
      todaySupplierPayments: 0,
      todayExpenses: 0,
      outstandingCustomers: 0,
      outstandingSuppliers: 0,
      unpaidCustomers: [],
      unpaidSuppliers: [],
      recentActivity: [],
    });
    vi.spyOn(businessService, "getSales").mockResolvedValue([]);
    vi.spyOn(businessService, "getBusinessExpenses").mockResolvedValue([]);
    vi.spyOn(businessService, "getPurchases").mockResolvedValue([]);

    renderWithProviders(<ReportsPage />);

    await waitFor(() => {
      expect(screen.getByText(/Gross Profit/i)).toBeInTheDocument();
      expect(screen.getByText(/Inventory Valuation/i)).toBeInTheDocument();
    });
    expect(screen.getAllByText(/600\.000/).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/2\.500\.000/).length).toBeGreaterThan(0);
  });

  it("sends expectedUpdatedAtUtc when editing a product", async () => {
    const product: Product = {
      id: "prod-1",
      name: "Arabica Beans",
      unit: "kg",
      defaultPrice: 200000,
      costPrice: 120000,
      stockQuantity: 10,
      trackInventory: true,
      currency: "VND",
      isActive: true,
      createdAt: "2026-12-01T00:00:00Z",
      updatedAt: "2026-12-19T10:00:00.000Z",
    };

    vi.spyOn(businessService, "getProductsPaged").mockResolvedValue({
      items: [product],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    vi.spyOn(businessService, "getProducts").mockResolvedValue([product]);
    vi.spyOn(businessService, "getProductUnits").mockResolvedValue(["kg"]);
    vi.spyOn(businessService, "getProductCategories").mockResolvedValue([]);
    const updateSpy = vi.spyOn(businessService, "updateProduct").mockResolvedValue(product);

    renderWithProviders(<ProductsPage />);

    await waitFor(() => {
      expect(screen.getByText("Arabica Beans")).toBeInTheDocument();
    });

    const editBtn = screen.getByRole("button", { name: /edit arabica beans/i });
    fireEvent.click(editBtn);

    const saveBtn = await screen.findByRole("button", { name: /save changes|save product|update/i });
    fireEvent.click(saveBtn);

    await waitFor(() => {
      expect(updateSpy).toHaveBeenCalledWith(
        "prod-1",
        expect.objectContaining({ expectedUpdatedAtUtc: "2026-12-19T10:00:00.000Z" })
      );
    });
  });

  it("sends expectedUpdatedAtUtc when editing a customer", async () => {
    const customer: BusinessCustomer = {
      id: "cust-1",
      name: "Minh Nguyen",
      status: "Active",
      currency: "VND",
      totalSales: 0,
      totalPaid: 0,
      outstandingBalance: 0,
      salesCount: 0,
      createdAt: "2026-12-01T00:00:00Z",
      updatedAt: "2026-12-19T11:30:00.000Z",
    };

    vi.spyOn(businessService, "getCustomersPaged").mockResolvedValue({
      items: [customer],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    const updateSpy = vi.spyOn(businessService, "updateCustomer").mockResolvedValue(customer);

    renderWithProviders(<CustomersPage />);

    await waitFor(() => {
      expect(screen.getByText("Minh Nguyen")).toBeInTheDocument();
    });

    const editBtn = screen.getByRole("button", { name: /edit minh nguyen/i });
    fireEvent.click(editBtn);

    const saveBtn = await screen.findByRole("button", { name: /save changes|save customer|update/i });
    fireEvent.click(saveBtn);

    await waitFor(() => {
      expect(updateSpy).toHaveBeenCalledWith(
        "cust-1",
        expect.objectContaining({ expectedUpdatedAtUtc: "2026-12-19T11:30:00.000Z" })
      );
    });
  });
});
