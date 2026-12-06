import { ApiError, isServerUnreachable, readFromServer } from "../../api/client";
import type { Chain, CutOffs, Product, Settings, Store } from "../../api/types";
import { readOfflineCopy, saveOfflineCopy, wipeOfflineCopy, type OfflineCopy } from "./offlineCopy";
import { queuedFor, wipeQueueOf } from "./sightingQueue";
import { resetOfflineStatus } from "./status";

// The account the server last said is signed in (undefined until it has, e.g. when the app opens offline).
let signedInAccount: string | undefined;
let running: Promise<void> | null = null;
let again = false;
// Set while the account signs out on purpose: nothing of it is saved on the phone again.
let signingOut = false;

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
  if (signingOut) return Promise.resolve();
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
      readFromServer<Product[]>("/products"),
      readFromServer<Store[]>("/stores"),
      readFromServer<Chain[]>("/chains"),
      readFromServer<CutOffs[]>("/cut-offs"),
      readFromServer<Settings>("/settings"),
    ]);
    // The account may have changed while this was fetching: never save one account's data under another.
    if (accountId !== signedInAccount || signingOut) return;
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

/**
 * The account whose data is on the phone: the one the server last said is signed in, else (the app opened with
 * no network) the offline copy's. Undefined when neither is known.
 */
export async function accountOnPhone(): Promise<string | undefined> {
  return signedInAccount ?? (await readOfflineCopy())?.accountId;
}

/** How many Sightings signing out would discard: those waiting for the account whose data is on the phone. */
export async function waitingOnPhone(): Promise<number> {
  const accountId = await accountOnPhone();
  return accountId ? (await queuedFor(accountId)).length : 0;
}

/**
 * Before signing out on purpose: wipes the offline copy and the account's waiting Sightings (other accounts'
 * stay), so a shared phone keeps nothing of it. Nothing is saved again until `stayedSignedIn`.
 */
export async function wipeAccountFromPhone(): Promise<void> {
  signingOut = true;
  const accountId = await accountOnPhone();
  await wipeOfflineCopy();
  if (accountId) await wipeQueueOf(accountId);
  forgetSignedInAccount();
  resetOfflineStatus();
}

/** Signing out did not happen: the phone may save the account's data again. */
export function stayedSignedIn(): void {
  signingOut = false;
}

/** Whether the account is signing out on purpose. */
export const isSigningOut = () => signingOut;
