import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { ReceiptModal } from "@/components/business/ReceiptModal";
import type { Sale } from "@/services/businessService";

const sampleVndSale: Sale = {
  id: "sale-1",
  saleNumber: "SALE-20261207-0001",
  customerId: "cust-1",
  customerName: "Chị Lan",
  currency: "VND",
  totalAmount: 540000,
  paidAmount: 200000,
  outstandingBalance: 340000,
  paymentStatus: "Partially paid",
  status: "Posted",
  notes: "Giao sáng",
  soldAt: "2026-12-07T08:00:00Z",
  createdAt: "2026-12-07T08:00:00Z",
  items: [
    {
      id: "item-1",
      productId: "prod-1",
      productName: "Tôm sú",
      unit: "kg",
      quantity: 2,
      unitPrice: 270000,
      lineTotal: 540000,
    },
  ],
  payments: [],
};

describe("ReceiptModal VietQR safety and localization (TEN-UX-002)", () => {
  it("hides VietQR when merchant bank settings are unconfigured and never renders hardcoded dummy account", () => {
    render(
      <LanguageProvider defaultLanguage="vi">
        <ReceiptModal
          open
          onOpenChange={() => {}}
          sale={sampleVndSale}
          companyName="Hải Sản Cô Ba"
        />
      </LanguageProvider>,
    );

    expect(screen.getByText("Hải Sản Cô Ba")).toBeInTheDocument();
    expect(screen.getByText("Trả một phần")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /VietQR/i })).not.toBeInTheDocument();
    expect(screen.getByText(/Thêm tài khoản ngân hàng trong Cài đặt/i)).toBeInTheDocument();
    expect(document.body.innerHTML).not.toContain("0901234567");
  });

  it("renders VietQR using tenant configured bank details and custom receipt footer", () => {
    render(
      <LanguageProvider defaultLanguage="vi">
        <ReceiptModal
          open
          onOpenChange={() => {}}
          sale={sampleVndSale}
          companyName="Hải Sản Cô Ba"
          bankBin="VCB"
          bankAccountNumber="1023456789"
          bankAccountName="NGUYEN THI BA"
          receiptFooter="Hẹn gặp lại quý khách ngày mai!"
        />
      </LanguageProvider>,
    );

    expect(screen.getByText("Hẹn gặp lại quý khách ngày mai!")).toBeInTheDocument();
    const qrButton = screen.getByRole("button", { name: /VietQR/i });
    fireEvent.click(qrButton);

    const qrImg = screen.getByAltText("VietQR") as HTMLImageElement;
    expect(qrImg.src).toContain("https://img.vietqr.io/image/VCB-1023456789-compact2.png");
    expect(qrImg.src).toContain("amount=340000");
    expect(qrImg.src).toContain("accountName=NGUYEN%20THI%20BA");
    expect(qrImg.src).not.toContain("0901234567");
  });
});
