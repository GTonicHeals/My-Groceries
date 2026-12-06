import { describe, expect, it } from "vitest";
import cases from "../../../shared/unit-price-cases.json";
import type { PriceBasis } from "../../api/types";
import { deriveUnitPrice } from "./unitPrice";

type Row = { name: string; price: number; packageSize: number; basis?: string; quantity?: number; unitPrice: number | null };

// The same table the server's tests read (shared/unit-price-cases.json): the phone and the server derive alike.
describe("Unit price of the tag being entered", () => {
  it.each(cases as Row[])("matches the server for $name", ({ price, packageSize, basis, quantity, unitPrice }) => {
    expect(deriveUnitPrice({ price, packageSize, basis: basis as PriceBasis | undefined, quantity })).toBe(unitPrice);
  });
});
