import type { DisplayUnits, Measure, PriceBasis } from "../../api/types";
import { baseUnit } from "../catalog/units";
import { basisLabel } from "../verdict/unitPrice";

/** How an account wants prices shown: its currency symbol and display units. */
export interface PriceDisplay {
  currencySymbol: string;
  displayUnits: DisplayUnits;
}

/** What US display units use instead of kg and L: how many base units one is, and its label. */
const US_UNIT: Partial<Record<Measure, { baseUnits: number; label: string }>> = {
  Weight: { baseUnits: 0.45359237, label: "lb" },
  Volume: { baseUnits: 3.785411784, label: "gal" },
};

/** Two decimals, more only when the amount has them (a Unit price such as 2.495). */
const amount = new Intl.NumberFormat("en", { minimumFractionDigits: 2, maximumFractionDigits: 4, useGrouping: false });

/** An amount inside a Condition's default wording, as the server words it: up to two decimals, none when whole. */
const wordingAmount = new Intl.NumberFormat("en", { minimumFractionDigits: 0, maximumFractionDigits: 2, useGrouping: false });

/** "€5" or "€2.5": the amount in a MultiBuy's default wording ("2 for €5"), identical to what the server stores. */
export function conditionAmount(symbol: string, value: number): string {
  return `${symbol}${wordingAmount.format(value)}`;
}

export function formatMoney(symbol: string, value: number): string {
  return `${symbol}${amount.format(value)}`;
}

/**
 * A Unit price (always stored per base unit: kg, L, each) as displayed: converted for the account's display
 * units only here, for reading. Comparisons such as the Verdict stay on the base-unit value.
 */
export function displayUnitPrice(value: number, measure: Measure, units: DisplayUnits): { value: number; unit: string } {
  const us = units === "US" ? US_UNIT[measure] : undefined;
  return us ? { value: value * us.baseUnits, unit: us.label } : { value, unit: baseUnit(measure) };
}

/** A Unit price for reading: "$2.50 / L", or "$9.46 / gal" in US units. */
export function formatUnitPrice(display: PriceDisplay, value: number, measure: Measure): string {
  const shown = displayUnitPrice(value, measure, display.displayUnits);
  return `${formatMoney(display.currencySymbol, shown.value)} / ${shown.unit}`;
}

/** A price as printed: "$3.99 / lb" for a weighed good, just "$5.00" for a package. */
export function formatTagPrice(display: PriceDisplay, value: number, basis: PriceBasis): string {
  const money = formatMoney(display.currencySymbol, value);
  return basis === "Package" ? money : `${money} / ${basisLabel(basis)}`;
}
