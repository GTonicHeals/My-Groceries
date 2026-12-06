import type { Chain, CutOffs, Product, Settings, Store } from "../../api/types";
import { withDb } from "./db";

/**
 * What the phone keeps of one account so scanning, Store-from-GPS and the Verdict work with no network or with
 * the server off: Products (with their Items and barcodes), Stores, Chains, every Product's cut-offs and the
 * settings, as the server last served them, tagged with the account they belong to.
 */
export interface OfflineCopy {
  accountId: string;
  /** When it was saved (ISO 8601). */
  savedAt: string;
  products: Product[];
  stores: Store[];
  chains: Chain[];
  cutOffs: CutOffs[];
  settings: Settings;
}

const COPY_KEY = "copy";

/** The saved copy, or undefined when there is none. */
export function readOfflineCopy(): Promise<OfflineCopy | undefined> {
  return withDb((db) => db.get("copy", COPY_KEY));
}

/** Replaces the saved copy. */
export function saveOfflineCopy(copy: OfflineCopy): Promise<void> {
  return withDb(async (db) => {
    await db.put("copy", copy, COPY_KEY);
  });
}

/** Removes the saved copy. */
export function wipeOfflineCopy(): Promise<void> {
  return withDb((db) => db.delete("copy", COPY_KEY));
}
