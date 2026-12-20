import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { renderHook, act, render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import CustomersPage from "@/pages/business/CustomersPage";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { businessService, BusinessCustomer } from "@/services/businessService";
import * as csvExport from "@/lib/csvExport";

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

describe("useDebouncedValue", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("debounces rapid updates until 300ms after the last change", () => {
    const { result, rerender } = renderHook(
      ({ value, delay }) => useDebouncedValue(value, delay),
      { initialProps: { value: "a", delay: 300 } }
    );

    expect(result.current).toBe("a");

    rerender({ value: "ab", delay: 300 });
    act(() => {
      vi.advanceTimersByTime(150);
    });
    expect(result.current).toBe("a");

    rerender({ value: "abc", delay: 300 });
    act(() => {
      vi.advanceTimersByTime(299);
    });
    expect(result.current).toBe("a");

    act(() => {
      vi.advanceTimersByTime(1);
    });
    expect(result.current).toBe("abc");
  });
});

describe("Full-dataset filtered CSV export", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    localStorage.setItem("tenvora_lang", "en");
  });

  it("fetches up to 5000 filtered rows instead of exporting only the current 20-row page", async () => {
    const firstPageCustomer: BusinessCustomer = {
      id: "c1",
      name: "Customer 1",
      status: "Active",
      currency: "VND",
      totalSales: 100000,
      totalPaid: 0,
      outstandingBalance: 100000,
      salesCount: 1,
      createdAt: "2026-12-01T00:00:00Z",
    };
    const allCustomers: BusinessCustomer[] = Array.from({ length: 35 }, (_, idx) => ({
      ...firstPageCustomer,
      id: `c${idx + 1}`,
      name: `Customer ${idx + 1}`,
    }));

    const pagedSpy = vi.spyOn(businessService, "getCustomersPaged").mockImplementation(
      async (_search, _status, _page, pageSize) => ({
        items: pageSize === 5000 ? allCustomers : [firstPageCustomer],
        totalCount: 35,
        page: 1,
        pageSize: pageSize ?? 20,
        totalPages: pageSize === 5000 ? 1 : 2,
      })
    );
    const csvSpy = vi.spyOn(csvExport, "exportToCsv").mockImplementation(() => {});

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <LanguageProvider>
          <MemoryRouter>
            <CustomersPage />
          </MemoryRouter>
        </LanguageProvider>
      </QueryClientProvider>
    );

    await waitFor(() => {
      expect(screen.getByText("Customer 1")).toBeInTheDocument();
    });

    const exportBtn = screen.getByRole("button", { name: /export csv/i });
    fireEvent.click(exportBtn);

    await waitFor(() => {
      expect(pagedSpy).toHaveBeenCalledWith("", "Active", 1, 5000);
      expect(csvSpy).toHaveBeenCalledTimes(1);
    });
    expect(csvSpy.mock.calls[0][2]).toHaveLength(35);
  });
});
