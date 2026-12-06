import type { Measure } from "../../api/types";

/**
 * Package sizes are stored in a Product's base unit (kg, L, each). People enter and read them in natural units
 * (500 g, 2 L, 12); this is the one place that converts, so the rest of the client only sees base units.
 */
const UNITS: Record<Measure, { base: string; entry: { unit: string; perBase: number; toBase: number }[] }> = {
  Weight: {
    base: "kg",
    entry: [
      { unit: "g", perBase: 1000, toBase: 0.001 },
      { unit: "kg", perBase: 1, toBase: 1 },
      { unit: "oz", perBase: 1 / 0.028349523125, toBase: 0.028349523125 },
      { unit: "lb", perBase: 1 / 0.45359237, toBase: 0.45359237 },
    ],
  },
  Volume: {
    base: "L",
    entry: [
      { unit: "mL", perBase: 1000, toBase: 0.001 },
      { unit: "L", perBase: 1, toBase: 1 },
      { unit: "fl oz", perBase: 1 / 0.0295735295625, toBase: 0.0295735295625 },
      { unit: "gal", perBase: 1 / 3.785411784, toBase: 3.785411784 },
    ],
  },
  Count: { base: "each", entry: [{ unit: "each", perBase: 1, toBase: 1 }] },
};

/** Stored sizes keep six decimals: enough for any package, and free of floating-point noise. */
const round = (n: number, places = 6) => Number(n.toFixed(places));

export function baseUnit(measure: Measure): string {
  return UNITS[measure].base;
}

/** The units a size can be entered in for this Measure, smallest first. */
export function entryUnits(measure: Measure): string[] {
  return UNITS[measure].entry.map((u) => u.unit);
}

/** An amount in an entry unit, as a size in the Product's base unit. */
export function toBaseUnits(amount: number, unit: string, measure: Measure): number {
  const found = UNITS[measure].entry.find((u) => u.unit === unit);
  if (!found) throw new Error(`Unknown unit ${unit} for ${measure}`);
  return round(amount * found.toBase);
}

/**
 * A stored size as the amount and unit to show: g or mL below one base unit, otherwise kg or L. Reading rounds to
 * three places; a form passes six (what is stored) so that reopening it never alters a value.
 */
export function splitSize(base: number, measure: Measure, places = 3): { amount: string; unit: string } {
  const { entry } = UNITS[measure];
  const unit = base < 1 && entry.length > 1 ? entry[0] : (entry.find((u) => u.toBase === 1) ?? entry[0]);
  return { amount: String(round(base * unit.perBase, places)), unit: unit.unit };
}

/** A stored size for reading, such as "500 g", "2 L" or "12 each". */
export function formatSize(base: number, measure: Measure): string {
  const { amount, unit } = splitSize(base, measure);
  return `${amount} ${unit}`;
}
