import { api, ApiError, isServerUnreachable } from "../../api/client";
import type { Chain, CutOffs, Product, Settings, Store } from "../../api/types";
import { readOfflineCopy, saveOfflineCopy, wipeOfflineCopy, type OfflineCopy } from "./offlineCopy";

// The account the server last said is signed in (undefined until it has, e.g. when the app opens offline).
let signedInAccount: string | undefined;
let running: Promise<void> | null = null;
let again = false;

/**
 * The offline copy the screens may fall back to: only the signed-in account's. With nobody known to be signed in
 * (the app opened with no network), the copy on the phone is the last account's, which is still this user's
 * session: an expired session keeps its copy.
 */
export async function usableOfflineCopy(): Promise<OfflineCopy | undefined> {
  const copy = await readOfflineCopy();
  return copy && (signedInAccount === undefined || copy.accountId === signedInAccount) ? copy : undefined;
}

/**
 * Saves a fresh offline copy of `accountId`'s data from the server. A copy of another account is wiped first,
 * before anything is fetched, so it is never shown again even if the fetch fails. Calls while a refresh runs
 * are folded into one more refresh after it. Failures keep the copy as it was.
 */
export function refreshOfflineCopy(accountId: string): Promise<void> {
  signedInAccount = accountId;
  if (running) {
    again = true;
    return running;
  }
  running = (async () => {
    do {
      again = false;
      await refreshOnce(signedInAccount!);
    } while (again);
  })().finally(() => {
    running = null;
  });
  return running;
}

async function refreshOnce(accountId: string) {
  try {
    const saved = await readOfflineCopy();
    if (saved && saved.accountId !== accountId) await wipeOfflineCopy();
    const [products, stores, chains, cutOffs, settings] = await Promise.all([
      api<Product[]>("/products"),
      api<Store[]>("/stores"),
      api<Chain[]>("/chains"),
      api<CutOffs[]>("/cut-offs"),
      api<Settings>("/settings"),
    ]);
    // The account may have changed while this was fetching: never save one account's data under another.
    if (accountId !== signedInAccount) return;
    await saveOfflineCopy({ accountId, savedAt: new Date().toISOString(), products, stores, chains, cutOffs, settings });
  } catch (e) {
    // No network or a refused session (already sent to sign in): try again next time. API errors are logged by api().
    if (!isServerUnreachable(e) && !(e instanceof ApiError)) console.error("Saving the offline copy failed", e);
  }
}

/** Resolves once no refresh of the offline copy is running. */
export async function offlineCopyIdle(): Promise<void> {
  while (running) await running;
}

/** Forgets which account is signed in (until the server says again). */
export function forgetSignedInAccount(): void {
  signedInAccount = undefined;
}
