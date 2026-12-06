const percent = (from: number, to: number) => Math.round(((from - to) / from) * 100);

/**
 * What the shelf tag claims to save: its "regular price" against the effective price on the tag, as a whole
 * percent. Only what the store says, never the Verdict.
 */
export function storeSaysPercent(claimedRegularPrice: number, effectivePrice: number): number {
  return percent(claimedRegularPrice, effectivePrice);
}

/**
 * What the user's own history says: the Typical price (the server's) against the Unit price entered, as a
 * whole percent; null when there is no Typical price.
 */
export function historySaysPercent(typicalPrice: number | null, unitPrice: number): number | null {
  return typicalPrice !== null && typicalPrice > 0 ? percent(typicalPrice, unitPrice) : null;
}
