/// <reference types="vitest/config" />
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { VitePWA } from "vite-plugin-pwa";
import { pwaOptions } from "./pwa.config.ts";

// `dotnet run --project server/MyGroceries.Api --launch-profile https`
const backend = "https://localhost:7290";

export default defineConfig({
  plugins: [react(), VitePWA(pwaOptions)],
  build: {
    outDir: "dist",
    emptyOutDir: true,
  },
  server: {
    proxy: {
      "/api": { target: backend, secure: false, changeOrigin: false },
      "/Account": { target: backend, secure: false, changeOrigin: false },
      "/account.css": { target: backend, secure: false, changeOrigin: false },
      "/passkeys.js": { target: backend, secure: false, changeOrigin: false },
    },
  },
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["src/test/setup.ts"],
    css: { modules: { classNameStrategy: "non-scoped" } },
  },
});
