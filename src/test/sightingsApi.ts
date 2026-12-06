import { http, HttpResponse } from "msw";
import type { Product, Sighting, SightingInput, Store } from "../api/types";
import { deriveUnitPrice } from "../features/verdict/unitPrice";

export function storeFixture(overrides: Partial<Store> = {}): Store {
  return { id: 1, name: "Maxi Laurier", latitude: null, longitude: null, chainId: null, ...overrides };
}

type StoredSighting = SightingInput & { id: string };

/** A Sighting as the fixture store keeps it: only what was entered (names and Unit price are derived on read). */
export function sightingFixture(overrides: Partial<StoredSighting> = {}): StoredSighting {
  return {
    id: "11111111-1111-4111-8111-111111111111",
    itemId: 1,
    storeId: 1,
    date: "2026-12-05",
    price: 5,
    basis: "Package",
    isSpecial: false,
    condition: null,
    claimedRegularPrice: null,
    ...overrides,
  };
}

/**
 * An in-memory stand-in for the Store and Sighting API, like the server: Sightings are saved under the id the
 * client sends (the same id again returns the existing one) and read back with the Item and Store names and a
 * Unit price derived from the Item's current size in `products` (pass `catalogApi(...).products`).
 * `requests` records every write's JSON body in order. Use `server.use(...api.handlers)`.
 */
export function sightingsApi({
  products,
  stores: initialStores = [],
  sightings: initialSightings = [],
}: {
  products: Product[];
  stores?: Store[];
  sightings?: StoredSighting[];
}) {
  const stores: Store[] = structuredClone(initialStores);
  const sightings: StoredSighting[] = structuredClone(initialSightings);
  const requests: { method: string; path: string; body: unknown }[] = [];
  let nextStoreId = 500;

  const itemOf = (id: number) => products.flatMap((p) => p.items).find((i) => i.id === id);
  const view = (s: StoredSighting): Sighting => {
    const item = itemOf(s.itemId)!;
    return {
      ...s,
      itemName: item.name,
      storeName: stores.find((x) => x.id === s.storeId)?.name ?? "",
      source: "Shelf",
      unitPrice: deriveUnitPrice({
        price: s.price,
        packageSize: item.packageSize,
        productMeasure: products.find((p) => p.id === item.productId)!.measure,
        soldAs: item.soldAs,
        conversion: item.conversion,
        basis: s.basis,
        quantity: s.condition?.quantity ?? undefined,
      }),
    };
  };
  /** As the server does: a Condition's wording is always filled in. */
  const worded = (body: SightingInput): SightingInput => ({
    ...body,
    condition: body.condition && {
      ...body.condition,
      text: body.condition.text || (body.condition.kind === "Member" ? "Member price" : `${body.condition.quantity} for $${body.price}`),
    },
  });
  const record = async (request: Request, path: string) => {
    const text = await request.clone().text();
    requests.push({ method: request.method, path, body: text ? JSON.parse(text) : undefined });
  };
  const bad = (detail: string) => HttpResponse.json({ title: "Bad Request", status: 400, detail }, { status: 400 });

  const handlers = [
    http.get("/api/stores", () => HttpResponse.json(stores)),
    http.post("/api/stores", async ({ request }) => {
      await record(request, "/stores");
      const { name, latitude, longitude } = (await request.json()) as { name: string; latitude?: number; longitude?: number };
      if (!name.trim()) return bad("Name is required.");
      const store: Store = { id: nextStoreId++, name: name.trim(), latitude: latitude ?? null, longitude: longitude ?? null, chainId: null };
      stores.push(store);
      return HttpResponse.json(store, { status: 201 });
    }),
    http.put("/api/stores/:id/position", async ({ request, params }) => {
      await record(request, `/stores/${params.id}/position`);
      const store = stores.find((s) => s.id === Number(params.id));
      if (!store) return new HttpResponse(null, { status: 404 });
      const { latitude, longitude } = (await request.json()) as { latitude: number; longitude: number };
      store.latitude = latitude;
      store.longitude = longitude;
      return HttpResponse.json(store);
    }),
    http.get("/api/products/:id/sightings", ({ params }) => {
      const product = products.find((p) => p.id === Number(params.id));
      if (!product) return new HttpResponse(null, { status: 404 });
      const ids = new Set(product.items.map((i) => i.id));
      const found = sightings.filter((s) => ids.has(s.itemId));
      // Newest date first; a later-saved Sighting of the same date comes first.
      found.reverse().sort((a, b) => (a.date < b.date ? 1 : a.date > b.date ? -1 : 0));
      return HttpResponse.json(found.map(view));
    }),
    http.post("/api/sightings", async ({ request }) => {
      await record(request, "/sightings");
      const body = (await request.json()) as StoredSighting;
      const existing = sightings.find((s) => s.id === body.id);
      if (existing) return HttpResponse.json(view(existing));
      if (!(body.price > 0)) return bad("Price must be more than zero.");
      const stored = { ...worded(body), id: body.id };
      sightings.push(stored);
      return HttpResponse.json(view(stored), { status: 201 });
    }),
    http.put("/api/sightings/:id", async ({ request, params }) => {
      await record(request, `/sightings/${params.id}`);
      const existing = sightings.find((s) => s.id === params.id);
      if (!existing) return new HttpResponse(null, { status: 404 });
      const body = (await request.json()) as SightingInput;
      if (!(body.price > 0)) return bad("Price must be more than zero.");
      Object.assign(existing, worded(body));
      return HttpResponse.json(view(existing));
    }),
    http.delete("/api/sightings/:id", async ({ request, params }) => {
      await record(request, `/sightings/${params.id}`);
      const index = sightings.findIndex((s) => s.id === params.id);
      if (index < 0) return new HttpResponse(null, { status: 404 });
      sightings.splice(index, 1);
      return new HttpResponse(null, { status: 204 });
    }),
  ];

  return { handlers, stores, sightings, requests };
}
