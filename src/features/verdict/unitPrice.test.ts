import { describe, expect, it } from "vitest";
import cases from "../../../shared/unit-price-cases.json";
import { deriveUnitPrice } from "./unitPrice";

// The same table the server's tests read (shared/unit-price-cases.json): the phone and the server derive alike.
describe("Unit price of the price being entered", () => {
  it.each(cases)("matches the server for $name", ({ price, packageSize, unitPrice }) => {
    expect(deriveUnitPrice(price, packageSize)).toBe(unitPrice);
  });
});
