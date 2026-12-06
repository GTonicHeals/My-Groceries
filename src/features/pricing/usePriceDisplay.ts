import { useSettings } from "../../api/settings";
import type { Measure, PriceBasis } from "../../api/types";
import { conditionAmount, formatMoney, formatTagPrice, formatUnitPrice, type PriceDisplay } from "./pricing";

const DEFAULTS: PriceDisplay = { currencySymbol: "$", displayUnits: "Metric" };

/** The account's price formatting ("$" and Metric until its settings have loaded): the way every price is shown. */
export function usePriceDisplay() {
  const settings = useSettings().data;
  const display: PriceDisplay = settings
    ? { currencySymbol: settings.currencySymbol, displayUnits: settings.displayUnits }
    : DEFAULTS;
  return {
    currencySymbol: display.currencySymbol,
    money: (value: number) => formatMoney(display.currencySymbol, value),
    conditionAmount: (value: number) => conditionAmount(display.currencySymbol, value),
    unitPrice: (value: number, measure: Measure) => formatUnitPrice(display, value, measure),
    tagPrice: (value: number, basis: PriceBasis) => formatTagPrice(display, value, basis),
  };
}
