import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import { noHistoryFixture } from "./cutOffsApi";
import { meFixture, settingsFixture } from "./fixtures";

/**
 * The mocked API. Defaults cover what every signed-in screen asks for; a test adds or overrides handlers
 * with `server.use(...)` (reset after each test).
 */
export const server = setupServer(
  http.get("/api/me", () => HttpResponse.json(meFixture())),
  http.get("/api/settings", () => HttpResponse.json(settingsFixture())),
  http.get("/api/products/:id/cut-offs", ({ params }) => HttpResponse.json(noHistoryFixture(Number(params.id)))),
  http.get("/api/stores", () => HttpResponse.json([])),
  // What the app also reads to save its offline copy, when it opens online and after each write.
  http.get("/api/products", () => HttpResponse.json([])),
  http.get("/api/chains", () => HttpResponse.json([])),
  http.get("/api/cut-offs", () => HttpResponse.json([])),
  http.get("/api/products/:id/sightings", () => HttpResponse.json([])),
  // Nothing known about any barcode, unless a test teaches it some (see barcodeLookupApi).
  http.get("/api/barcode-lookup/:code", () => new HttpResponse(null, { status: 204 })),
  // Receipt reading is off (no reader configured), unless a test turns it on (see receiptsApi).
  http.get("/api/receipts/availability", () => HttpResponse.json({ available: false })),
  // No Trips (Home asks, to offer them when receipts are off).
  http.get("/api/trips", () => HttpResponse.json([])),
  http.get("/api/antiforgery/token", () => HttpResponse.json({ token: "test-csrf-token" })),
);
