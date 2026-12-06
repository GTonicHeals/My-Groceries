import type { CutOffs } from "../../api/types";

export type Verdict = "BestPrice" | "Deal" | "NotADeal" | "NotEnoughHistory";

export const VERDICT_LABEL: Record<Verdict, string> = {
  BestPrice: "Best price",
  Deal: "Deal",
  NotADeal: "Not a deal",
  NotEnoughHistory: "Not enough history",
};

/**
 * The Verdict for a Unit price: a comparison against the cut-offs the server served, nothing more. The
 * statistics (Typical price, Deal threshold, Best price) are the server's.
 */
export function verdictFor(unitPrice: number, cutOffs: CutOffs): Verdict {
  if (cutOffs.status !== "Ready") return "NotEnoughHistory";
  if (cutOffs.bestPriceAtOrBelow !== null && unitPrice <= cutOffs.bestPriceAtOrBelow) return "BestPrice";
  if (cutOffs.dealBelow !== null && unitPrice <= cutOffs.dealBelow) return "Deal";
  return "NotADeal";
}

/** Whether a Unit price is outside the plausible range, so saving it deserves an "are you sure?". */
export function isImplausible(unitPrice: number, cutOffs: CutOffs): boolean {
  const range = cutOffs.plausibleRange;
  return cutOffs.status === "Ready" && range !== null && (unitPrice < range.low || unitPrice > range.high);
}
