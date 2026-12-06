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
  http.get("/api/products/:id/sightings", () => HttpResponse.json([])),
  // Nothing known about any barcode, unless a test teaches it some (see barcodeLookupApi).
  http.get("/api/barcode-lookup/:code", () => new HttpResponse(null, { status: 204 })),
  http.get("/api/antiforgery/token", () => HttpResponse.json({ token: "test-csrf-token" })),
);
