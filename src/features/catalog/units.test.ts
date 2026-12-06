import { describe, expect, it } from "vitest";
import { baseUnit, entryUnits, formatSize, splitSize, toBaseUnits } from "./units";

describe("toBaseUnits", () => {
  it.each([
    [500, "g", "Weight", 0.5],
    [1.5, "kg", "Weight", 1.5],
    [1, "lb", "Weight", 0.453592],
    [8, "oz", "Weight", 0.226796],
    [250, "mL", "Volume", 0.25],
    [2, "L", "Volume", 2],
    [12, "fl oz", "Volume", 0.354882],
    [1, "gal", "Volume", 3.785412],
    [12, "each", "Count", 12],
  ] as const)("%s %s of a %s Product is %s in its base unit", (amount, unit, measure, base) => {
    expect(toBaseUnits(amount, unit, measure)).toBe(base);
  });

  it("refuses a unit that does not fit the Measure", () => {
    expect(() => toBaseUnits(1, "L", "Weight")).toThrow("Unknown unit L for Weight");
  });
});

describe("entry units", () => {
  it("offers the natural units of each Measure, smallest first", () => {
    expect(entryUnits("Weight")).toEqual(["g", "kg", "oz", "lb"]);
    expect(entryUnits("Volume")).toEqual(["mL", "L", "fl oz", "gal"]);
    expect(entryUnits("Count")).toEqual(["each"]);
  });

  it("names the base unit of each Measure", () => {
    expect([baseUnit("Weight"), baseUnit("Volume"), baseUnit("Count")]).toEqual(["kg", "L", "each"]);
  });
});

describe("formatSize", () => {
  it.each([
    [0.5, "Weight", "500 g"],
    [1, "Weight", "1 kg"],
    [1.5, "Weight", "1.5 kg"],
    [0.454, "Weight", "454 g"],
    [0.25, "Volume", "250 mL"],
    [2, "Volume", "2 L"],
    [12, "Count", "12 each"],
    [1, "Count", "1 each"],
  ] as const)("%s of a %s Product reads %s", (base, measure, text) => {
    expect(formatSize(base, measure)).toBe(text);
  });
});

describe("splitSize", () => {
  it("gives the amount and unit a form shows for a stored size", () => {
    expect(splitSize(0.5, "Weight")).toEqual({ amount: "500", unit: "g" });
    expect(splitSize(2, "Volume")).toEqual({ amount: "2", unit: "L" });
    expect(splitSize(12, "Count")).toEqual({ amount: "12", unit: "each" });
  });

  it("converts back to the stored size", () => {
    const { amount, unit } = splitSize(0.454, "Weight");
    expect(toBaseUnits(Number(amount), unit, "Weight")).toBe(0.454);
  });
});
