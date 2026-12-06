import { onlineManager } from "@tanstack/react-query";
import { waitFor } from "@testing-library/react";
import { http, HttpResponse } from "msw";
import { expect } from "vitest";
import App from "../App";
import type { CutOffs, Product, Store } from "../api/types";
import { readOfflineCopy, type OfflineCopy } from "../features/offline/offlineCopy";
import { readSightingQueue } from "../features/offline/sightingQueue";
import { catalogApi, itemFixture, productFixture } from "./catalogApi";
import { cutOffsFixture } from "./cutOffsApi";
import { meFixture, settingsFixture } from "./fixtures";
import { renderWithProviders } from "./render";
import { server } from "./server";
import { sightingsApi, storeFixture } from "./sightingsApi";

/** The offline copy as it is saved on the phone (in-memory IndexedDB in tests). */
export const savedOfflineCopy = readOfflineCopy;

/** Every Sighting waiting on the phone to be sent, whichever account it belongs to, in the order saved. */
export const savedSightingQueue = readSightingQueue;

/** The barcode on the milk's package, a 12-digit UPC-A; the server stores it as the EAN-13 "0" + code. */
export const UPC_A = "012345678905";
/** Where Maxi Laurier is. */
export const HERE = { latitude: 45.5017, longitude: -73.5673 };

/** 2% milk with one Item, Natrel 2% milk 2 L (id 11), which has a barcode. */
export const milk = () =>
  productFixture({
    id: 1,
    name: "2% milk",
    measure: "Volume",
    items: [itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", brand: "Natrel", packageSize: 2, barcode: "0" + UPC_A })],
  });
export const maxi = () => storeFixture({ id: 1, name: "Maxi Laurier", ...HERE });

/**
 * The server as account `id` sees it (signed in, prices in €): by default 2% milk, Maxi Laurier, and cut-offs of
 * Best price 2, Deal below 2.7 per L. Its handlers go in front of any earlier account's.
 */
export function accountApi(
  id: string,
  { products = [milk()], stores = [maxi()], cutOffs = [cutOffsFixture({ productId: 1 })] }: { products?: Product[]; stores?: Store[]; cutOffs?: CutOffs[] } = {},
) {
  const catalog = catalogApi(products);
  const sightings = sightingsApi({ products: catalog.products, stores });
  server.use(
    http.get("/api/me", () => HttpResponse.json(meFixture({ id, email: `${id}@example.test` }))),
    http.get("/api/settings", () => HttpResponse.json(settingsFixture({ currencySymbol: "€" }))),
    http.get("/api/cut-offs", () => HttpResponse.json(cutOffs)),
    http.get("/api/products/:id/cut-offs", ({ params }) => HttpResponse.json(cutOffs.find((c) => c.productId === Number(params.id)))),
    ...catalog.handlers,
    ...sightings.handlers,
  );
  return { catalog, sightings };
}

/**
 * Opens the app online (Home) and closes it once its offline copy is saved and `until` holds for it (by default:
 * it belongs to `accountId`).
 */
export async function openAppOnline(accountId: string, until: (copy: OfflineCopy) => boolean = () => true) {
  const { unmount } = renderWithProviders(<App />);
  await waitFor(async () => {
    const copy = await readOfflineCopy();
    expect(copy?.accountId).toBe(accountId);
    expect(until(copy!)).toBe(true);
  });
  unmount();
}

let down = false;

/**
 * No signal: every API request fails as a fetch does with no network (or with the server off), and the browser
 * says it is offline. Handlers added after this one still answer.
 */
export function networkDown() {
  down = true;
  // A handler that returns nothing hands the request on to the next one: the account's, once the network is back.
  server.use(http.all("/api/*", () => (down ? HttpResponse.error() : undefined)));
  onlineManager.setOnline(false);
}

/** The signal is back: requests reach the server again, and the browser says it is online. */
export function networkBack() {
  down = false;
  onlineManager.setOnline(true);
  window.dispatchEvent(new Event("online"));
}
