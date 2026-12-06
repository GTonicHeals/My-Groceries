import { http, HttpResponse } from "msw";
import type { Chain, Store } from "../api/types";

export function chainFixture(overrides: Partial<Chain> = {}): Chain {
  return { id: 1, name: "Maxi", ...overrides };
}

const problem = (status: number, detail: string) => HttpResponse.json({ status, detail }, { status });

/**
 * An in-memory stand-in for the Store and Chain management API, like the server: names are trimmed, Chain names
 * are unique ignoring case (409), a Store with Sightings (`sightingCounts` by Store id) cannot be removed (409),
 * and removing a Chain detaches its Stores. `requests` records every write's JSON body in order.
 */
export function storesApi({
  stores: initialStores = [],
  chains: initialChains = [],
  sightingCounts = {},
}: {
  stores?: Store[];
  chains?: Chain[];
  sightingCounts?: Record<number, number>;
} = {}) {
  const stores: Store[] = structuredClone(initialStores);
  const chains: Chain[] = structuredClone(initialChains);
  const requests: { method: string; path: string; body: unknown }[] = [];
  let nextChainId = 900;

  const record = async (request: Request, path: string) => {
    const text = await request.clone().text();
    requests.push({ method: request.method, path, body: text ? JSON.parse(text) : undefined });
  };
  const taken = (name: string, exceptId?: number) =>
    chains.some((ch) => ch.id !== exceptId && ch.name.toLowerCase() === name.toLowerCase());

  const handlers = [
    http.get("/api/stores", () => HttpResponse.json(stores)),
    http.put("/api/stores/:id", async ({ request, params }) => {
      await record(request, `/stores/${params.id}`);
      const store = stores.find((s) => s.id === Number(params.id));
      const body = (await request.json()) as { name: string; chainId: number | null };
      if (!store) return new HttpResponse(null, { status: 404 });
      if (!body.name.trim()) return problem(400, "Name is required.");
      if (body.chainId !== null && !chains.some((ch) => ch.id === body.chainId)) return new HttpResponse(null, { status: 404 });
      store.name = body.name.trim();
      store.chainId = body.chainId;
      return HttpResponse.json(store);
    }),
    http.delete("/api/stores/:id", async ({ request, params }) => {
      await record(request, `/stores/${params.id}`);
      const index = stores.findIndex((s) => s.id === Number(params.id));
      if (index < 0) return new HttpResponse(null, { status: 404 });
      const count = sightingCounts[Number(params.id)] ?? 0;
      if (count > 0) {
        return problem(409, `This Store has ${count} Sighting${count === 1 ? "" : "s"}, so it cannot be removed. Delete or move its Sightings first.`);
      }
      stores.splice(index, 1);
      return new HttpResponse(null, { status: 204 });
    }),
    http.get("/api/chains", () => HttpResponse.json([...chains].sort((a, b) => a.name.toLowerCase().localeCompare(b.name.toLowerCase())))),
    http.post("/api/chains", async ({ request }) => {
      await record(request, "/chains");
      const { name } = (await request.json()) as { name: string };
      if (!name.trim()) return problem(400, "Name is required.");
      if (taken(name.trim())) return problem(409, `You already have a Chain named ${name.trim()}.`);
      const chain = { id: nextChainId++, name: name.trim() };
      chains.push(chain);
      return HttpResponse.json(chain, { status: 201 });
    }),
    http.put("/api/chains/:id", async ({ request, params }) => {
      await record(request, `/chains/${params.id}`);
      const chain = chains.find((ch) => ch.id === Number(params.id));
      if (!chain) return new HttpResponse(null, { status: 404 });
      const { name } = (await request.json()) as { name: string };
      if (taken(name.trim(), chain.id)) return problem(409, `You already have a Chain named ${name.trim()}.`);
      chain.name = name.trim();
      return HttpResponse.json(chain);
    }),
    http.delete("/api/chains/:id", async ({ request, params }) => {
      await record(request, `/chains/${params.id}`);
      const index = chains.findIndex((ch) => ch.id === Number(params.id));
      if (index < 0) return new HttpResponse(null, { status: 404 });
      chains.splice(index, 1);
      for (const s of stores) if (s.chainId === Number(params.id)) s.chainId = null;
      return new HttpResponse(null, { status: 204 });
    }),
  ];

  return { handlers, stores, chains, requests };
}
