import "@testing-library/jest-dom/vitest";
import "fake-indexeddb/auto";
import { IDBFactory } from "fake-indexeddb";
import { afterAll, afterEach, beforeAll } from "vitest";
import { cleanup } from "@testing-library/react";
import { onlineManager } from "@tanstack/react-query";
import { resetOfflineStatus } from "../features/offline/status";
import { forgetSignedInAccount, offlineCopyIdle } from "../features/offline/sync";
import { server } from "./server";

// Any request without a handler fails the test: every API call a screen makes is declared.
beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(async () => {
  cleanup();
  // A refresh of the offline copy still in flight finishes against this test's handlers. The next test starts
  // with an empty IndexedDB (in memory), no offline indicator and the browser online.
  await offlineCopyIdle();
  server.resetHandlers();
  globalThis.indexedDB = new IDBFactory();
  forgetSignedInAccount();
  resetOfflineStatus();
  onlineManager.setOnline(true);
});
afterAll(() => server.close());
