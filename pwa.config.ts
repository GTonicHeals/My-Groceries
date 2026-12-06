import type { VitePWAOptions } from "vite-plugin-pwa";

/**
 * Paths the server renders or answers itself: the JSON API and the account pages (sign-in, sign-up, passkeys...).
 * A navigation to one always goes to the server, never to the cached app shell.
 */
export const SERVER_PATHS = [/^\/api(\/|$)/i, /^\/account(\/|$)/i];

/** Whether the service worker answers a navigation to `pathname` with the cached app shell. */
export const isClientRoute = (pathname: string) => !SERVER_PATHS.some((path) => path.test(pathname));

/**
 * The installable app: a web app manifest, and a service worker (Workbox) that precaches the app shell (the built
 * client) so the app opens from the home screen with no network or with the server off. It caches nothing else:
 * API responses are never cached by it (the offline copy in IndexedDB is the app's own).
 */
export const pwaOptions: Partial<VitePWAOptions> = {
  registerType: "autoUpdate",
  injectRegister: "script",
  includeAssets: ["icon.svg"],
  manifest: {
    name: "My Groceries",
    short_name: "My Groceries",
    description: "Record grocery prices and see at the shelf whether a price is a deal.",
    start_url: "/",
    scope: "/",
    display: "standalone",
    background_color: "#f5f7f2",
    theme_color: "#2f7d32",
    icons: [
      { src: "/icon-192.png", sizes: "192x192", type: "image/png", purpose: "any" },
      { src: "/icon-512.png", sizes: "512x512", type: "image/png", purpose: "any" },
      { src: "/icon-512.png", sizes: "512x512", type: "image/png", purpose: "maskable" },
    ],
  },
  workbox: {
    globPatterns: ["**/*.{js,css,html,svg,png}"],
    navigateFallback: "/index.html",
    navigateFallbackDenylist: SERVER_PATHS,
    runtimeCaching: [],
    cleanupOutdatedCaches: true,
  },
};
