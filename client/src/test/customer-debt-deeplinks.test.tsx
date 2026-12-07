import { render, screen, waitFor, fireEvent } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { LanguageProvider } from "@/contexts/LanguageContext";
import * as AuthContextModule from "@/contexts/AuthContext";
import { businessService } from "@/services/businessService";
import CustomersPage from "@/pages/business/CustomersPage";
import CustomerDetailPage from "@/pages/business/CustomerDetailPage";

vi.mock("@/components/DashboardLayout", () => ({
  DashboardLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

describe("Customer debt deep links, server totals & Edit Customer (TEN-UX-005)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();
    vi.spyOn(AuthContextModule, "useAuth").mockReturnValue({
      user: {
        id: "owner-1",
        tenantId: "tenant-1",
        email: "owner@example.com",
        role: "TenantAdmin",
        isActive: true,
        preferredCurrency: "VND",
        companyName: "Hải Sản Cô Ba",
        onboardingCompleted: true,
      },
      isAuthenticated: true,
      isLoading: false,
      login: vi.fn(),
      googleLogin: vi.fn(),
      register: vi.fn(),
      setPassword: vi.fn(),
      completeOnboarding: vi.fn(),
      updateSettings: vi.fn(),
      logout: vi.fn(),
      refreshProfile: vi.fn(),
    });
  });

  it("reads ?debt=has_debt and ?search= deep links and renders server-returned totalOutstanding", async () => {
    const spy = vi.spyOn(businessService, "getCustomersPaged").mockResolvedValue({
      items: [
        {
          id: "cust-1",
          name: "Chị Lan",
          phone: "0912345678",
          status: "Active",
          currency: "VND",
          totalSales: 900000,
          totalPaid: 0,
          outstandingBalance: 900000,
          salesCount: 1,
          createdAt: "2026-12-07T08:00:00Z",
        },
      ],
      totalCount: 3,
      page: 1,
      pageSize: 20,
      totalPages: 2,
      totalOutstanding: 1800000,
    });

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    render(
      <QueryClientProvider client={queryClient}>
        <LanguageProvider defaultLanguage="vi">
          <MemoryRouter initialEntries={["/customers?debt=has_debt&search=Lan"]}>
            <Routes>
              <Route path="/customers" element={<CustomersPage />} />
            </Routes>
          </MemoryRouter>
        </LanguageProvider>
      </QueryClientProvider>,
    );

    await waitFor(() => {
      expect(spy).toHaveBeenCalledWith("Lan", "Active", 1, 20, true, "balance_desc");
    });

    // Displays server-returned cross-page totalOutstanding (1.800.000 ₫), not page-only 900.000 ₫
    expect(await screen.findByText("1.800.000 ₫")).toBeInTheDocument();
  });

  it("renders Edit Customer dialog on CustomerDetailPage and submits updateCustomer", async () => {
    vi.spyOn(businessService, "getCustomer").mockResolvedValue({
      customer: {
        id: "cust-1",
        name: "Chị Lan",
        phone: "0912345678",
        status: "Active",
        currency: "VND",
        totalSales: 900000,
        totalPaid: 0,
        outstandingBalance: 900000,
        salesCount: 1,
        createdAt: "2026-12-07T08:00:00Z",
      },
      sales: [],
      payments: [],
    });
    const updateSpy = vi.spyOn(businessService, "updateCustomer").mockResolvedValue({
      id: "cust-1",
      name: "Chị Lan Hải Sản",
      phone: "0912345678",
      status: "Active",
      currency: "VND",
      totalSales: 900000,
      totalPaid: 0,
      outstandingBalance: 900000,
      salesCount: 1,
      createdAt: "2026-12-07T08:00:00Z",
    });

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    render(
      <QueryClientProvider client={queryClient}>
        <LanguageProvider defaultLanguage="vi">
          <MemoryRouter initialEntries={["/customers/cust-1"]}>
            <Routes>
              <Route path="/customers/:id" element={<CustomerDetailPage />} />
            </Routes>
          </MemoryRouter>
        </LanguageProvider>
      </QueryClientProvider>,
    );

    const editBtn = await screen.findByRole("button", { name: /Sửa khách hàng/i });
    fireEvent.click(editBtn);

    const nameInput = await screen.findByLabelText(/Tên khách hàng/i);
    fireEvent.change(nameInput, { target: { value: "Chị Lan Hải Sản" } });
    fireEvent.click(screen.getByRole("button", { name: /Lưu thay đổi/i }));

    await waitFor(() => {
      expect(updateSpy).toHaveBeenCalledWith(
        "cust-1",
        expect.objectContaining({ name: "Chị Lan Hải Sản" }),
      );
    });
  });
});
