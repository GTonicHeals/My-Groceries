import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import { meFixture } from "./fixtures";

/**
 * The mocked API. Defaults cover what every signed-in screen asks for; a test adds or overrides handlers
 * with `server.use(...)` (reset after each test).
 */
export const server = setupServer(
  http.get("/api/me", () => HttpResponse.json(meFixture())),
  http.get("/api/settings", () => HttpResponse.json({ currencySymbol: "$" })),
  http.get("/api/stores", () => HttpResponse.json([])),
  http.get("/api/products/:id/sightings", () => HttpResponse.json([])),
  http.get("/api/antiforgery/token", () => HttpResponse.json({ token: "test-csrf-token" })),
);
