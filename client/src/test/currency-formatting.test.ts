import { afterEach, describe, expect, it } from "vitest";
import {
  formatAppDate,
  formatEditableMoney,
  formatMoney,
  isZeroDecimalCurrency,
  parseMoneyInput,
} from "@/lib/formatting";
import { businessMoney } from "@/services/businessService";

describe("VND and multi-currency formatting (TEN-UX-001)", () => {
  afterEach(() => {
    document.documentElement.lang = "en";
    localStorage.removeItem("tenvora_lang");
  });

  it("formats VND with 0 decimals, dot separators, and trailing symbol regardless of active language", () => {
    document.documentElement.lang = "en";
    expect(formatMoney(150000, "VND")).toBe("150.000 ₫");
    expect(formatMoney(1250000, "vnd")).toBe("1.250.000 ₫");
    expect(formatMoney(150000.4, "VND")).toBe("150.000 ₫");
    expect(businessMoney(150000, "VND")).toBe("150.000 ₫");

    document.documentElement.lang = "vi";
    expect(businessMoney(1250000, "VND")).toBe("1.250.000 ₫");
  });

  it("preserves 2-decimal formatting for non-VND currencies", () => {
    document.documentElement.lang = "en";
    expect(isZeroDecimalCurrency("USD")).toBe(false);
    expect(isZeroDecimalCurrency("VND")).toBe(true);
    expect(formatMoney(12.5, "USD")).toContain("12.50");
    expect(formatMoney(1250.75, "USD")).toContain("1,250.75");
  });

  it("parses VND dotted/comma thousands and preserves USD decimals", () => {
    expect(parseMoneyInput("150.000", "VND")).toBe(150000);
    expect(parseMoneyInput("1.250.000", "VND")).toBe(1250000);
    expect(parseMoneyInput("150,000", "VND")).toBe(150000);
    expect(parseMoneyInput("150000", "VND")).toBe(150000);
    expect(parseMoneyInput("150.000 ₫", "VND")).toBe(150000);

    expect(parseMoneyInput("12.50", "USD", "en")).toBe(12.5);
    expect(parseMoneyInput("1,250.50", "USD", "en")).toBe(1250.5);
  });

  it("formats editable money strings without trailing .0 for VND", () => {
    expect(formatEditableMoney(150000, "VND")).toBe("150.000");
    expect(formatEditableMoney(0, "VND")).toBe("0");
    expect(formatEditableMoney(12.5, "USD")).toBe("12.5");
  });

  it("formats dates using active Tenvora language instead of OS locale", () => {
    const sample = new Date("2026-12-07T10:00:00Z");
    document.documentElement.lang = "vi";
    expect(formatAppDate(sample)).toBe(sample.toLocaleDateString("vi-VN"));

    document.documentElement.lang = "en";
    expect(formatAppDate(sample)).toBe(sample.toLocaleDateString("en-US"));
  });
});
