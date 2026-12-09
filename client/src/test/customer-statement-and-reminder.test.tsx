import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { CustomerStatementModal } from "@/components/business/CustomerStatementModal";
import { DebtReminderModal } from "@/components/business/DebtReminderModal";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { businessService, BusinessCustomer, CustomerStatement, Sale } from "@/services/businessService";

const sampleCustomer: BusinessCustomer = {
  id: "cust-1",
  name: "Chị Lan",
  phone: "0912345678",
  address: "12 Nguyễn Trãi, Q1",
  status: "Active",
  currency: "VND",
  totalSales: 500000,
  totalPaid: 200000,
  outstandingBalance: 300000,
  salesCount: 2,
  createdAt: "2026-11-01T00:00:00Z",
};

const sampleStatement: CustomerStatement = {
  customer: sampleCustomer,
  openingBalance: 0,
  totalDebits: 500000,
  totalCredits: 200000,
  closingBalance: 300000,
  entries: [
    {
      date: "2026-11-05T08:00:00Z",
      type: "Sale",
      reference: "SALE-20261105-0001",
      description: "Gạo ST25",
      debit: 200000,
      credit: 0,
      runningBalance: 200000,
    },
    {
      date: "2026-12-03T09:00:00Z",
      type: "Sale",
      reference: "SALE-20261203-0002",
      description: "Tôm sú tươi",
      debit: 300000,
      credit: 0,
      runningBalance: 500000,
    },
    {
      date: "2026-12-05T10:00:00Z",
      type: "Payment",
      reference: "PAY-001",
      description: "Tiền mặt",
      debit: 0,
      credit: 200000,
      runningBalance: 300000,
    },
  ],
};

const sampleSales: Sale[] = [
  {
    id: "sale-2",
    saleNumber: "SALE-20261203-0002",
    customerId: sampleCustomer.id,
    customerName: sampleCustomer.name,
    currency: "VND",
    totalAmount: 300000,
    paidAmount: 0,
    outstandingBalance: 300000,
    paymentStatus: "Unpaid",
    status: "Posted",
    soldAt: "2026-12-03T09:00:00Z",
    createdAt: "2026-12-03T09:00:00Z",
    items: [],
    payments: [],
  },
];

describe("TEN-UX-009: CustomerStatementModal & DebtReminderModal", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.setItem("tenvora_lang", "vi");
  });

  it("filters CustomerStatementModal entries by date range and prints via CSP-safe Blob URL instead of raw window.print", async () => {
    vi.spyOn(businessService, "getCustomerStatement").mockResolvedValue(sampleStatement);
    const windowPrintSpy = vi.spyOn(window, "print").mockImplementation(() => {});
    const createObjectUrlSpy = vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:statement-preview");
    const openSpy = vi.spyOn(window, "open").mockReturnValue({
      opener: null,
      addEventListener: vi.fn(),
      focus: vi.fn(),
      print: vi.fn(),
    } as unknown as Window);

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <LanguageProvider defaultLanguage="vi">
          <CustomerStatementModal
            open={true}
            onOpenChange={vi.fn()}
            customerId={sampleCustomer.id}
            customerName={sampleCustomer.name}
            companyName="Tiệm Hải Sản Cô Ba"
          />
        </LanguageProvider>
      </QueryClientProvider>,
    );

    expect(await screen.findByText("SALE-20261105-0001")).toBeInTheDocument();
    expect(screen.getByText("SALE-20261203-0002")).toBeInTheDocument();

    const fromInput = screen.getByLabelText("Từ ngày");
    fireEvent.change(fromInput, { target: { value: "2026-12-01" } });

    await waitFor(() => {
      expect(screen.queryByText("SALE-20261105-0001")).not.toBeInTheDocument();
      expect(screen.getByText("SALE-20261203-0002")).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole("button", { name: /In sao kê/i }));
    expect(createObjectUrlSpy).toHaveBeenCalledTimes(1);
    expect(openSpy).toHaveBeenCalledWith("blob:statement-preview", "_blank");
    expect(windowPrintSpy).not.toHaveBeenCalled();
  });

  it("renders real shop name and unpaid invoice details in DebtReminderModal", () => {
    render(
      <LanguageProvider defaultLanguage="vi">
        <DebtReminderModal
          open={true}
          onOpenChange={vi.fn()}
          customer={sampleCustomer}
          sales={sampleSales}
          storeName="Tiệm Hải Sản Cô Ba"
        />
      </LanguageProvider>,
    );

    const textarea = screen.getByRole("textbox") as HTMLTextAreaElement;
    expect(textarea.value).toContain("Tiệm Hải Sản Cô Ba");
    expect(textarea.value).toContain("Chị Lan");
    expect(textarea.value).toContain("SALE-20261203-0002");
  });
});
