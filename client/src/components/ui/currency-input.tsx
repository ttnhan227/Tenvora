import * as React from "react";
import { Input } from "@/components/ui/input";
import {
  formatEditableMoney,
  isZeroDecimalCurrency,
  parseMoneyInput,
} from "@/lib/formatting";

export interface CurrencyInputProps
  extends Omit<
    React.ComponentProps<typeof Input>,
    "type" | "value" | "onChange" | "inputMode"
  > {
  currency?: string;
  value: number | string;
  onValueChange: (value: number) => void;
  allowEmptyZero?: boolean;
}

export const CurrencyInput = React.forwardRef<HTMLInputElement, CurrencyInputProps>(
  (
    {
      currency = "VND",
      value,
      onValueChange,
      allowEmptyZero = true,
      step,
      ...props
    },
    ref,
  ) => {
    const isVnd = isZeroDecimalCurrency(currency);

    if (!isVnd) {
      const displayValue =
        allowEmptyZero && (value === 0 || value === "0") ? "" : value;
      return (
        <Input
          ref={ref}
          type="number"
          step={step ?? "any"}
          value={displayValue}
          onChange={(e) => {
            const raw = e.target.value;
            onValueChange(raw === "" ? 0 : Number(raw));
          }}
          {...props}
        />
      );
    }

    const numericValue =
      typeof value === "number" ? value : parseMoneyInput(value, currency);
    const displayValue =
      allowEmptyZero && numericValue === 0
        ? ""
        : formatEditableMoney(numericValue, currency);

    return (
      <Input
        ref={ref}
        type="text"
        inputMode="numeric"
        value={displayValue}
        onChange={(e) => {
          const digitsOnly = e.target.value.replace(/[^\d]/g, "");
          if (!digitsOnly) {
            onValueChange(0);
            return;
          }
          onValueChange(Number(digitsOnly));
        }}
        {...props}
      />
    );
  },
);

CurrencyInput.displayName = "CurrencyInput";
