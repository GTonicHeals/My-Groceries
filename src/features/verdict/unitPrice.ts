/**
 * The phone's Unit price for a price being entered (before tax, per base unit of the Product's Measure):
 * the one place it is derived on the client. It mirrors the server's derivation, and both are tested against
 * shared/unit-price-cases.json so they cannot drift. Null when there is no Unit price.
 */
export function deriveUnitPrice(price: number, packageSize: number): number | null {
  if (!(packageSize > 0)) return null;
  // Normalise floating-point noise first, then round half up to four decimals, as the server does.
  return Math.round(Number(((price / packageSize) * 1e4).toPrecision(12))) / 1e4;
}
