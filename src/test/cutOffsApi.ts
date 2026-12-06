import { http, HttpResponse } from "msw";
import type { CutOffs } from "../api/types";

/** Cut-offs for a Product with enough history by default: Best price 2, Deal below 2.7, plausible 1 to 9. */
export function cutOffsFixture(overrides: Partial<CutOffs> = {}): CutOffs {
  return {
    productId: 1,
    status: "Ready",
    sightingCount: 5,
    bestPriceAtOrBelow: 2,
    bestPriceSeenAt: { storeName: "IGA", date: "2026-11-20" },
    typicalPrice: 3,
    dealBelow: 2.7,
    plausibleRange: { low: 1, high: 9 },
    ...overrides,
  };
}

/** The cut-offs of a Product nothing has been seen for. */
export function noHistoryFixture(productId = 1): CutOffs {
  return {
    productId,
    status: "NotEnoughHistory",
    sightingCount: 0,
    bestPriceAtOrBelow: null,
    bestPriceSeenAt: null,
    typicalPrice: null,
    dealBelow: null,
    plausibleRange: null,
  };
}

/** The cut-offs the fake API serves for every Product. */
export const cutOffsHandler = (cutOffs: CutOffs) =>
  http.get("/api/products/:id/cut-offs", ({ params }) => HttpResponse.json({ ...cutOffs, productId: Number(params.id) }));
