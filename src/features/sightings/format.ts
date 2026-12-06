import type { Measure, PriceBasis } from "../../api/types";
import { baseUnit } from "../catalog/units";
import { basisLabel } from "../verdict/unitPrice";

/** Two decimals, more only when the amount has them (a Unit price such as 2.495). */
const amount = new Intl.NumberFormat("en", { minimumFractionDigits: 2, maximumFractionDigits: 4, useGrouping: false });

export function formatMoney(symbol: string, value: number): string {
  return `${symbol}${amount.format(value)}`;
}

/** A price as printed: "$3.99 / lb" for a weighed good, just "$5.00" for a package. */
export function formatTagPrice(symbol: string, value: number, basis: PriceBasis): string {
  return basis === "Package" ? formatMoney(symbol, value) : `${formatMoney(symbol, value)} / ${basisLabel(basis)}`;
}

/** A Unit price for reading, per the Product's base unit: "$2.50 / L". */
export function formatUnitPrice(symbol: string, value: number, measure: Measure): string {
  return `${formatMoney(symbol, value)} / ${baseUnit(measure)}`;
}

/** Today's calendar date where the shopper is, "yyyy-MM-dd" (not the UTC date). */
export function todayLocal(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}
