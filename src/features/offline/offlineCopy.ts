import { openDB, type DBSchema } from "idb";
import type { Chain, CutOffs, Product, Settings, Store } from "../../api/types";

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

interface GroceriesDb extends DBSchema {
  /** One record, under COPY_KEY: the copy is always written whole, so it is never half one refresh, half another. */
  copy: { key: string; value: OfflineCopy };
}

const DB_NAME = "my-groceries";
/** Bump it, and add a step to `upgrade`, to add an object store (the Sighting queue). */
const DB_VERSION = 1;
const COPY_KEY = "copy";

async function withDb<T>(run: (db: Awaited<ReturnType<typeof open>>) => Promise<T>): Promise<T> {
  const db = await open();
  try {
    return await run(db);
  } finally {
    // Not kept open: an open connection would block a later version's upgrade in another tab.
    db.close();
  }
}

function open() {
  return openDB<GroceriesDb>(DB_NAME, DB_VERSION, {
    upgrade(db, oldVersion) {
      if (oldVersion < 1) db.createObjectStore("copy");
    },
  });
}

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
