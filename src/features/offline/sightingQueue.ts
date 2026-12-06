import type { SightingInput } from "../../api/types";
import { withDb } from "./db";

/**
 * A Sighting saved with no connection, waiting on the phone to be sent: the whole request, under the id the
 * phone gave it (so sending it twice keeps one), tagged with the account it belongs to.
 */
export interface QueuedSighting {
  /** Its place in the queue: the order it was saved in. */
  seq: number;
  accountId: string;
  sighting: { id: string } & SightingInput;
  /** What the list of waiting Sightings shows. */
  itemName: string;
  storeName: string;
  /** Why the server refused it (it then needs attention and is not sent again); null while it waits. */
  problem: string | null;
}

export type NewQueuedSighting = Omit<QueuedSighting, "seq" | "problem">;

const listeners = new Set<() => void>();

/** Calls `listener` after every change to the queue in this tab; returns the unsubscribe. */
export function onQueueChange(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

async function changing<T>(change: Promise<T>): Promise<T> {
  const result = await change;
  for (const listener of listeners) listener();
  return result;
}

/** Every waiting Sighting, whichever account it belongs to, in the order saved. */
export function readSightingQueue(): Promise<QueuedSighting[]> {
  return withDb((db) => db.getAll("queue"));
}

/** `accountId`'s waiting Sightings, in the order saved. */
export async function queuedFor(accountId: string): Promise<QueuedSighting[]> {
  return (await readSightingQueue()).filter((e) => e.accountId === accountId);
}

/** Puts a Sighting at the end of the queue. */
export function enqueueSighting(entry: NewQueuedSighting): Promise<void> {
  return changing(
    withDb(async (db) => {
      // The store numbers it (seq) as it is added.
      await db.add("queue", { ...entry, problem: null } as QueuedSighting);
    }),
  );
}

/** Takes a Sighting out of the queue: sent, or discarded by the user. */
export function removeQueued(seq: number): Promise<void> {
  return changing(withDb((db) => db.delete("queue", seq)));
}

/** Keeps a Sighting the server refused, with its reason, until the user tries it again or discards it. */
export const markNeedsAttention = (seq: number, problem: string) => setProblem(seq, problem);

/** Puts a Sighting that needed attention back to waiting, in its place in the order saved. */
export const markWaiting = (seq: number) => setProblem(seq, null);

function setProblem(seq: number, problem: string | null): Promise<void> {
  return changing(
    withDb(async (db) => {
      const entry = await db.get("queue", seq);
      if (entry) await db.put("queue", { ...entry, problem });
    }),
  );
}

/** Removes every waiting Sighting of `accountId`; other accounts' stay. */
export function wipeQueueOf(accountId: string): Promise<void> {
  return changing(
    withDb(async (db) => {
      const tx = db.transaction("queue", "readwrite");
      for (let cursor = await tx.store.openCursor(); cursor; cursor = await cursor.continue()) {
        if (cursor.value.accountId === accountId) await cursor.delete();
      }
      await tx.done;
    }),
  );
}
