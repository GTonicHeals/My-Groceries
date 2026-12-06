import { http, HttpResponse } from "msw";
import type { Item, ItemInput, Measure, Product } from "../api/types";

/** Builders for catalog API responses. Override only what a test cares about. */
export function itemFixture(overrides: Partial<Item> = {}): Item {
  return { id: 1, productId: 1, name: "Natrel 2% milk 2 L", brand: "Natrel", soldAs: "Volume", packageSize: 2, conversion: null, barcode: null, ...overrides };
}

export function productFixture(overrides: Partial<Product> = {}): Product {
  return { id: 1, name: "2% milk", measure: "Volume", items: [], ...overrides };
}

/**
 * An in-memory stand-in for the catalog API: the same routes, search and ids as the server, so a test can
 * follow a whole flow (create a Product, add an Item, search). Use `server.use(...api.handlers)`.
 * `requests` records the JSON body of every write, in order, for checking what the client sent.
 * `refuseDeleteWith` makes every delete answer 409 with that message (a Product or Item that has Sightings).
 */
export function catalogApi(initial: Product[] = [], { refuseDeleteWith }: { refuseDeleteWith?: string } = {}) {
  const products: Product[] = structuredClone(initial);
  const requests: { method: string; path: string; body: unknown }[] = [];
  let nextId = 1000;
  const refuse = () => HttpResponse.json({ title: "Conflict", status: 409, detail: refuseDeleteWith }, { status: 409 });

  const matches = (p: Product, q: string) => {
    const text = q.toLowerCase();
    return (
      p.name.toLowerCase().includes(text) ||
      p.items.some((i) => i.name.toLowerCase().includes(text) || (i.brand ?? "").toLowerCase().includes(text))
    );
  };
  const findItem = (id: number) => {
    for (const p of products) {
      const item = p.items.find((i) => i.id === id);
      if (item) return { product: p, item };
    }
    return undefined;
  };
  const record = async (request: Request, path: string) => {
    const text = await request.clone().text();
    requests.push({ method: request.method, path, body: text ? JSON.parse(text) : undefined });
  };

  const handlers = [
    http.get("/api/products", ({ request }) => {
      const q = new URL(request.url).searchParams.get("q")?.trim();
      const found = q ? products.filter((p) => matches(p, q)) : products;
      // Same order as the server: by name, ignoring case, by code unit (not locale).
      const key = (p: Product) => p.name.toLowerCase();
      return HttpResponse.json([...found].sort((a, b) => (key(a) < key(b) ? -1 : key(a) > key(b) ? 1 : a.id - b.id)));
    }),
    http.get("/api/products/:id", ({ params }) => {
      const p = products.find((x) => x.id === Number(params.id));
      return p ? HttpResponse.json(p) : new HttpResponse(null, { status: 404 });
    }),
    http.post("/api/products", async ({ request }) => {
      await record(request, "/products");
      const body = (await request.json()) as { name: string; measure: Measure };
      const p: Product = { id: nextId++, name: body.name.trim(), measure: body.measure, items: [] };
      products.push(p);
      return HttpResponse.json(p, { status: 201 });
    }),
    http.put("/api/products/:id", async ({ request, params }) => {
      await record(request, `/products/${params.id}`);
      const p = products.find((x) => x.id === Number(params.id));
      if (!p) return new HttpResponse(null, { status: 404 });
      const body = (await request.json()) as { name: string };
      if (!body.name.trim())
        return HttpResponse.json({ title: "Bad Request", status: 400, detail: "Name is required." }, { status: 400 });
      p.name = body.name.trim();
      return HttpResponse.json(p);
    }),
    http.delete("/api/products/:id", async ({ request, params }) => {
      await record(request, `/products/${params.id}`);
      if (refuseDeleteWith) return refuse();
      const index = products.findIndex((x) => x.id === Number(params.id));
      if (index < 0) return new HttpResponse(null, { status: 404 });
      products.splice(index, 1);
      return new HttpResponse(null, { status: 204 });
    }),
    http.post("/api/products/:id/items", async ({ request, params }) => {
      await record(request, `/products/${params.id}/items`);
      const p = products.find((x) => x.id === Number(params.id));
      if (!p) return new HttpResponse(null, { status: 404 });
      const body = (await request.json()) as ItemInput;
      const item: Item = { id: nextId++, productId: p.id, ...body };
      p.items.push(item);
      return HttpResponse.json(item, { status: 201 });
    }),
    http.get("/api/items/by-barcode/:code", ({ params }) => {
      for (const product of products) {
        const item = product.items.find((i) => i.barcode === params.code);
        if (item) return HttpResponse.json({ item, product: { id: product.id, name: product.name, measure: product.measure } });
      }
      return new HttpResponse(null, { status: 404 });
    }),
    http.put("/api/items/:id", async ({ request, params }) => {
      await record(request, `/items/${params.id}`);
      const found = findItem(Number(params.id));
      if (!found) return new HttpResponse(null, { status: 404 });
      Object.assign(found.item, (await request.json()) as ItemInput);
      return HttpResponse.json(found.item);
    }),
    // Like the server: the conversion survives only a move to a Product of the same Measure.
    http.post("/api/items/:id/move", async ({ request, params }) => {
      await record(request, `/items/${params.id}/move`);
      const found = findItem(Number(params.id));
      const { productId } = (await request.json()) as { productId: number };
      const target = products.find((p) => p.id === productId);
      if (!found || !target) return new HttpResponse(null, { status: 404 });
      if (target.id !== found.product.id) {
        if (target.measure !== found.product.measure) found.item.conversion = null;
        found.product.items = found.product.items.filter((i) => i.id !== found.item.id);
        found.item.productId = target.id;
        target.items.push(found.item);
      }
      return HttpResponse.json(found.item);
    }),
    http.delete("/api/items/:id", async ({ request, params }) => {
      await record(request, `/items/${params.id}`);
      if (refuseDeleteWith) return refuse();
      const found = findItem(Number(params.id));
      if (!found) return new HttpResponse(null, { status: 404 });
      found.product.items = found.product.items.filter((i) => i.id !== found.item.id);
      return new HttpResponse(null, { status: 204 });
    }),
  ];

  return { handlers, products, requests };
}
