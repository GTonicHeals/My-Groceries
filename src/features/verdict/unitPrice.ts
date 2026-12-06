import type { Measure, PriceBasis } from "../../api/types";

/**
 * What a tag's price can be per. A weight or volume unit is a fixed number of base units (kg, L), so a
 * per-weight price needs no Item size; these are the exact definitions the server uses.
 */
const BASES: Record<PriceBasis, { label: string; measure: Measure | null; baseUnits: number | null }> = {
  Package: { label: "package", measure: null, baseUnits: null },
  Kg: { label: "kg", measure: "Weight", baseUnits: 1 },
  G: { label: "g", measure: "Weight", baseUnits: 0.001 },
  Lb: { label: "lb", measure: "Weight", baseUnits: 0.45359237 },
  Oz: { label: "oz", measure: "Weight", baseUnits: 0.028349523125 },
  L: { label: "L", measure: "Volume", baseUnits: 1 },
  Ml: { label: "mL", measure: "Volume", baseUnits: 0.001 },
  FlOz: { label: "fl oz", measure: "Volume", baseUnits: 0.0295735295625 },
};

/** A basis as people write it: "package", "kg", "lb", "fl oz". */
export function basisLabel(basis: PriceBasis): string {
  return BASES[basis].label;
}

/**
 * The bases a tag can have: the package, and the weight or volume units of the Product's Measure or of the
 * Measure the Item is sold by (which defaults to the Product's).
 */
export function basesFor(productMeasure: Measure | undefined, soldAs: Measure | undefined = productMeasure): PriceBasis[] {
  return (Object.keys(BASES) as PriceBasis[]).filter(
    (b) => BASES[b].measure === null || BASES[b].measure === productMeasure || BASES[b].measure === soldAs,
  );
}

export interface TagPrice {
  /** The price as printed; a MultiBuy's total. */
  price: number;
  /** The Item's size in the base unit of `soldAs`, used for a package price. */
  packageSize: number;
  /** The Product's Measure, and the Measure the Item is sold by. */
  productMeasure: Measure;
  soldAs: Measure;
  /** Product base units per sold-as base unit; null when there is none. Needed only when sold differently. */
  conversion: number | null;
  basis?: PriceBasis;
  /** A MultiBuy's quantity: the price is the total for this many packages. */
  quantity?: number;
}

/** The price for one package (or one unit of the basis): a MultiBuy's total divided by its quantity. */
export function effectivePrice(price: number, quantity?: number): number {
  return quantity && quantity > 0 ? price / quantity : price;
}

/**
 * The phone's Unit price for a tag being entered (before tax, per base unit of the Product's Measure): the one
 * place it is derived on the client. It mirrors the server's derivation, and both are tested against
 * shared/unit-price-cases.json so they cannot drift. Null when there is no Unit price.
 */
export function deriveUnitPrice({
  price,
  packageSize,
  productMeasure,
  soldAs,
  conversion,
  basis = "Package",
  quantity,
}: TagPrice): number | null {
  const divisor = divisorFor(basis, packageSize, productMeasure, soldAs, conversion);
  if (divisor === null || !(divisor > 0)) return null;
  // Normalise floating-point noise first, then round half up to four decimals, as the server does.
  return Math.round(Number(((effectivePrice(price, quantity) / divisor) * 1e4).toPrecision(12))) / 1e4;
}

/** How many of the Product's base units the price is for; null when that cannot be known (a conversion is missing). */
function divisorFor(
  basis: PriceBasis,
  packageSize: number,
  productMeasure: Measure,
  soldAs: Measure,
  conversion: number | null,
): number | null {
  const { measure, baseUnits } = BASES[basis];
  const sizeOrUnit = baseUnits ?? packageSize;
  // A per-weight tag in the Product's own Measure needs no conversion; nor does an Item sold as its Product.
  if (measure === productMeasure || (measure === null && soldAs === productMeasure)) return sizeOrUnit;
  if (measure !== null && measure !== soldAs) return null;
  return conversion === null ? null : sizeOrUnit * conversion;
}

/** Whether an Item needs a conversion it does not have, so none of its Sightings can have a Unit price. */
export function needsConversion(item: { soldAs: Measure; conversion: number | null }, productMeasure: Measure): boolean {
  return item.soldAs !== productMeasure && item.conversion === null;
}
