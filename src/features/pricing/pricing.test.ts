import { describe, expect, it } from "vitest";
import { formatTagPrice, formatUnitPrice } from "./pricing";

const metric = { currencySymbol: "$", displayUnits: "Metric" } as const;
const us = { currencySymbol: "€", displayUnits: "US" } as const;

describe("formatUnitPrice", () => {
  it("shows a base-unit Unit price per kg, per L and per each in Metric", () => {
    expect(formatUnitPrice(metric, 10, "Weight")).toBe("$10.00 / kg");
    expect(formatUnitPrice(metric, 2.5, "Volume")).toBe("$2.50 / L");
    expect(formatUnitPrice(metric, 0.75, "Count")).toBe("$0.75 / each");
  });

  it("converts to per lb and per gal in US, with the account's symbol, and leaves counts per each", () => {
    expect(formatUnitPrice(us, 10, "Weight")).toBe("€4.5359 / lb");
    expect(formatUnitPrice(us, 2.5, "Volume")).toBe("€9.4635 / gal");
    expect(formatUnitPrice(us, 0.75, "Count")).toBe("€0.75 / each");
  });
});

describe("formatTagPrice", () => {
  it("prints the tag as entered, with the symbol and no conversion", () => {
    expect(formatTagPrice(us, 3.99, "Lb")).toBe("€3.99 / lb");
    expect(formatTagPrice(us, 5, "Package")).toBe("€5.00");
  });
});
