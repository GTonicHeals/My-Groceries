import { http, HttpResponse } from "msw";
import { afterEach, beforeEach, describe, expect, test, vi } from "vitest";
import { server } from "../test/server";
import { api, ApiError, errorText, isServerUnreachable } from "./client";

const assign = vi.fn();

beforeEach(() => {
  vi.stubGlobal("location", { ...window.location, assign });
  window.history.pushState({}, "", "/products?x=1");
});

afterEach(() => {
  vi.unstubAllGlobals();
  assign.mockClear();
});

// The CSRF token is cached in module scope, so tests that count token fetches reset modules.
async function freshClient() {
  vi.resetModules();
  return import("./client");
}

describe("api client", () => {
  test("GET sends no CSRF header and returns JSON", async () => {
    let csrf: string | null = "unset";
    server.use(
      http.get("/api/thing", ({ request }) => {
        csrf = request.headers.get("X-CSRF-TOKEN");
        return HttpResponse.json({ a: 1 });
      }),
    );
    await expect(api("/thing")).resolves.toEqual({ a: 1 });
    expect(csrf).toBeNull();
  });

  test("writes fetch the antiforgery token once and send it as X-CSRF-TOKEN on every write, including a bodyless DELETE", async () => {
    const { api: freshApi } = await freshClient();
    let tokenCalls = 0;
    const seen: (string | null)[] = [];
    server.use(
      http.get("/api/antiforgery/token", () => {
        tokenCalls++;
        return HttpResponse.json({ token: "tok-1" });
      }),
      http.put("/api/x", ({ request }) => {
        seen.push(request.headers.get("X-CSRF-TOKEN"));
        return HttpResponse.json({ ok: true });
      }),
      http.delete("/api/x/1", ({ request }) => {
        seen.push(request.headers.get("X-CSRF-TOKEN"));
        return new HttpResponse(null, { status: 204 });
      }),
    );
    await freshApi("/x", { method: "PUT", body: { n: 1 } });
    await freshApi("/x/1", { method: "DELETE" });
    expect(tokenCalls).toBe(1);
    expect(seen).toEqual(["tok-1", "tok-1"]);
  });

  test("a 401 sends the browser to sign in, returning to the current page afterwards", async () => {
    server.use(http.get("/api/thing", () => new HttpResponse(null, { status: 401 })));
    const err = (await api("/thing").catch((e) => e)) as ApiError;
    expect(err).toBeInstanceOf(ApiError);
    expect(err.status).toBe(401);
    expect(err.userMessage).toBe("");
    expect(assign).toHaveBeenCalledWith("/Account/Login?ReturnUrl=%2Fproducts%3Fx%3D1");
  });

  test("a 400 ProblemDetails gives its detail as the user message", async () => {
    server.use(
      http.get("/api/thing", () =>
        HttpResponse.json({ title: "Bad", detail: "Currency symbol is required." }, { status: 400 }),
      ),
    );
    const err = (await api("/thing").catch((e) => e)) as ApiError;
    expect(err.status).toBe(400);
    expect(err.userMessage).toBe("Currency symbol is required.");
  });

  test("a 500 gives a generic user message and logs the details", async () => {
    const spy = vi.spyOn(console, "error").mockImplementation(() => {});
    server.use(http.get("/api/thing", () => HttpResponse.json({ detail: "boom internals" }, { status: 500 })));
    const err = (await api("/thing").catch((e) => e)) as ApiError;
    expect(err.status).toBe(500);
    expect(err.userMessage).toBe("Something went wrong. Please try again.");
    expect(spy).toHaveBeenCalled();
    spy.mockRestore();
  });

  test("no answer at all (no network) means the server can't be reached, and is no reason to sign in", async () => {
    server.use(http.get("/api/thing", () => HttpResponse.error()));
    const err = await api("/thing").catch((e) => e);
    expect(isServerUnreachable(err)).toBe(true);
    expect(errorText(err)).toBe("The server can't be reached. Check your connection and try again.");
    expect(assign).not.toHaveBeenCalled();
  });

  test.each([502, 503, 504])("a %i (the proxy in front of a server that is off) means the server can't be reached", async (status) => {
    server.use(http.get("/api/thing", () => new HttpResponse(null, { status })));
    expect(isServerUnreachable(await api("/thing").catch((e) => e))).toBe(true);
  });

  test("a write with no network means the server can't be reached, even before the antiforgery token", async () => {
    const { api: freshApi, isServerUnreachable: unreachable } = await freshClient();
    server.use(http.get("/api/antiforgery/token", () => HttpResponse.error()));
    expect(unreachable(await freshApi("/x", { method: "POST", body: {} }).catch((e) => e))).toBe(true);
  });

  test("a 204 resolves to undefined", async () => {
    server.use(http.get("/api/thing", () => new HttpResponse(null, { status: 204 })));
    await expect(api("/thing")).resolves.toBeUndefined();
  });
});
