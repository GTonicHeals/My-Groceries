import { onlineManager } from "@tanstack/react-query";
import { waitFor } from "@testing-library/react";
import { http, HttpResponse } from "msw";
import { expect } from "vitest";
import App from "../App";
import { readOfflineCopy, type OfflineCopy } from "../features/offline/offlineCopy";
import { renderWithProviders } from "./render";
import { server } from "./server";

/** The offline copy as it is saved on the phone (in-memory IndexedDB in tests). */
export const savedOfflineCopy = readOfflineCopy;

/**
 * Opens the app online (Home) and closes it once its offline copy is saved and `until` holds for it (by default:
 * it belongs to `accountId`).
 */
export async function openAppOnline(accountId: string, until: (copy: OfflineCopy) => boolean = () => true) {
  const { unmount } = renderWithProviders(<App />);
  await waitFor(async () => {
    const copy = await readOfflineCopy();
    expect(copy?.accountId).toBe(accountId);
    expect(until(copy!)).toBe(true);
  });
  unmount();
}

/** No signal: every API request fails as a fetch does with no network (or with the server off), and the browser says it is offline. */
export function networkDown() {
  server.use(http.all("/api/*", () => HttpResponse.error()));
  onlineManager.setOnline(false);
}
