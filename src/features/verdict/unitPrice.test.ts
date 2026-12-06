import { describe, expect, it } from "vitest";
import cases from "../../../shared/unit-price-cases.json";
import type { Measure, PriceBasis } from "../../api/types";
import { basesFor, deriveUnitPrice, needsConversion } from "./unitPrice";

type Row = {
  name: string;
  price: number;
  packageSize: number;
  basis?: PriceBasis;
  quantity?: number;
  soldAs?: Measure;
  conversion?: number;
  productMeasure?: Measure;
  unitPrice: number | null;
};

const WEIGHT_BASES: (PriceBasis | undefined)[] = ["Kg", "G", "Lb", "Oz"];

// The same table the server's tests read (shared/unit-price-cases.json): the phone and the server derive alike.
// A row naming no Measure is plain: the Product is measured by what the basis counts (volume for a package).
describe("Unit price of the tag being entered", () => {
  it.each(cases as Row[])(
    "matches the server for $name",
    ({ price, packageSize, basis, quantity, soldAs, conversion, productMeasure, unitPrice }) => {
      const product: Measure = productMeasure ?? (WEIGHT_BASES.includes(basis) ? "Weight" : "Volume");
      expect(
        deriveUnitPrice({
          price,
          packageSize,
          basis,
          quantity,
          productMeasure: product,
          soldAs: soldAs ?? product,
          conversion: conversion ?? null,
        }),
      ).toBe(unitPrice);
    },
  );
});

describe("what an Item sold differently can be priced per", () => {
  it("offers the bases of the Product's Measure and of the Measure it is sold by", () => {
    expect(basesFor("Weight")).toEqual(["Package", "Kg", "G", "Lb", "Oz"]);
    expect(basesFor("Weight", "Count")).toEqual(["Package", "Kg", "G", "Lb", "Oz"]);
    expect(basesFor("Volume", "Weight")).toEqual(["Package", "Kg", "G", "Lb", "Oz", "L", "Ml", "FlOz"]);
  });

  it("needs a conversion only when sold differently and none is set", () => {
    expect(needsConversion({ soldAs: "Count", conversion: null }, "Weight")).toBe(true);
    expect(needsConversion({ soldAs: "Count", conversion: 0.12 }, "Weight")).toBe(false);
    expect(needsConversion({ soldAs: "Weight", conversion: null }, "Weight")).toBe(false);
  });
});
