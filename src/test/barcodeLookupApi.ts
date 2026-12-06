import { http, HttpResponse } from "msw";
import type { BarcodeSuggestion } from "../api/types";

export function suggestionFixture(overrides: Partial<BarcodeSuggestion> = {}): BarcodeSuggestion {
  return { name: "Spaghetti no. 5", brand: "Barilla", quantity: "450 g", size: 0.45, measure: "Weight", ...overrides };
}

/**
 * A stand-in for the barcode-lookup route: answers the suggestions it was given for a barcode, 204 for any other.
 * `fail` makes every lookup a server error; `delay` is a promise the answer waits for (a lookup still in flight).
 * Use `server.use(...api.handlers)`; `asked` lists the barcodes looked up.
 */
export function barcodeLookupApi(
  known: Record<string, BarcodeSuggestion> = {},
  { fail = false, delay }: { fail?: boolean; delay?: Promise<unknown> } = {},
) {
  const asked: string[] = [];
  const handlers = [
    http.get("/api/barcode-lookup/:code", async ({ params }) => {
      asked.push(String(params.code));
      await delay;
      if (fail) return HttpResponse.json({ title: "Server error", status: 500 }, { status: 500 });
      const found = known[String(params.code)];
      return found ? HttpResponse.json(found) : new HttpResponse(null, { status: 204 });
    }),
  ];
  return { handlers, asked };
}
