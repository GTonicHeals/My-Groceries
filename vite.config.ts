/// <reference types="vitest/config" />
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { VitePWA } from "vite-plugin-pwa";
import { pwaOptions } from "./pwa.config.ts";

// `dotnet run --project server/MyGroceries.Api --launch-profile https`
const backend = "https://localhost:7290";

// The browser talks plain http to Vite, Vite talks https to the server: xfwd sends X-Forwarded-Proto: http (and
// the client's address), so the server builds redirects and links on http://localhost:5173, not https.
const toBackend = { target: backend, secure: false, changeOrigin: false, xfwd: true };

export default defineConfig({
  plugins: [react(), VitePWA(pwaOptions)],
  build: {
    outDir: "dist",
    emptyOutDir: true,
  },
  server: {
    proxy: {
      "/api": toBackend,
      "/Account": toBackend,
      "/account.css": toBackend,
      "/passkeys.js": toBackend,
    },
  },
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["src/test/setup.ts"],
    css: { modules: { classNameStrategy: "non-scoped" } },
  },
});
