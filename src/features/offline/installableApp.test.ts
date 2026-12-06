import { describe, expect, it } from "vitest";
import { isClientRoute, pwaOptions } from "../../../pwa.config.ts";

describe("The installable app", () => {
  it("opens from the home screen as a standalone app called My Groceries", () => {
    expect(pwaOptions.manifest).toMatchObject({ name: "My Groceries", display: "standalone", start_url: "/" });
    const sizes = (pwaOptions.manifest ? pwaOptions.manifest.icons ?? [] : []).map((icon) => icon.sizes);
    expect(sizes).toEqual(expect.arrayContaining(["192x192", "512x512"]));
  });

  it.each(["/", "/record", "/scan", "/products/12", "/stores"])("answers a navigation to the app's %s with the cached app shell", (path) => {
    expect(isClientRoute(path)).toBe(true);
  });

  it.each(["/api/me", "/api", "/Account/Login", "/Account", "/account/manage/passkeys"])(
    "leaves a navigation to the server's %s to the server",
    (path) => {
      expect(isClientRoute(path)).toBe(false);
    },
  );

  it("caches no API response", () => {
    expect(pwaOptions.workbox?.runtimeCaching ?? []).toEqual([]);
  });
});
