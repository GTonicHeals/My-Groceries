import { openDB, type DBSchema, type IDBPDatabase } from "idb";
import type { OfflineCopy } from "./offlineCopy";
import type { QueuedSighting } from "./sightingQueue";

/** What the phone keeps in IndexedDB: the offline copy and the Sightings waiting to be sent. */
interface GroceriesDb extends DBSchema {
  /** One record, under COPY_KEY: the copy is always written whole, so it is never half one refresh, half another. */
  copy: { key: string; value: OfflineCopy };
  /** Sightings waiting to be sent, keyed by an increasing number: the order they were saved in. */
  queue: { key: number; value: QueuedSighting };
}

export type GroceriesDatabase = IDBPDatabase<GroceriesDb>;

const DB_NAME = "my-groceries";
/** Bump it, and add a step to `upgrade`, to add an object store. */
const DB_VERSION = 2;

/** Runs `run` on the database, opened for it and closed after. */
export async function withDb<T>(run: (db: GroceriesDatabase) => Promise<T>): Promise<T> {
  const db = await openDB<GroceriesDb>(DB_NAME, DB_VERSION, {
    upgrade(db, oldVersion) {
      if (oldVersion < 1) db.createObjectStore("copy");
      if (oldVersion < 2) db.createObjectStore("queue", { keyPath: "seq", autoIncrement: true });
    },
  });
  try {
    return await run(db);
  } finally {
    // Not kept open: an open connection would block a later version's upgrade in another tab.
    db.close();
  }
}
