import { onlineManager } from "@tanstack/react-query";
import { api, ApiError, errorText, isAntiforgeryRejection, isServerUnreachable, ServerUnreachableError } from "../../api/client";
import type { Sighting } from "../../api/types";
import { enqueueSighting, markNeedsAttention, queuedFor, removeQueued, type NewQueuedSighting } from "./sightingQueue";
import { accountOnPhone, isSigningOut, refreshOfflineCopy } from "./sync";

const recordOnServer = (sighting: NewQueuedSighting["sighting"]) => api<Sighting>("/sightings", { method: "POST", body: sighting });

/**
 * Records a new Sighting, or, with no connection (the phone is offline, or the request got no answer), puts it
 * in the queue under the same id for later: then resolves with null. Fails as the save did when there is no
 * account on the phone to keep it for.
 */
export async function recordOrQueueSighting(entry: Omit<NewQueuedSighting, "accountId">): Promise<Sighting | null> {
  let failure: unknown = new ServerUnreachableError();
  if (onlineManager.isOnline()) {
    try {
      return await recordOnServer(entry.sighting);
    } catch (e) {
      if (!isServerUnreachable(e)) throw e;
      failure = e;
    }
  }
  const accountId = await accountOnPhone();
  if (!accountId) throw failure;
  await enqueueSighting({ ...entry, accountId });
  return null;
}

// One run at a time in this tab; calls during a run are folded into one more run after it.
let running: Promise<number> | null = null;
let again = false;
let runFor = "";

/**
 * Sends `accountId`'s waiting Sightings to the server, one at a time in the order saved; resolves with how many
 * were sent. A Sighting the server refuses (a 4xx about it) is kept as needing attention and the run goes on. No
 * answer, a server failure, a passing answer (408, 429, a stale antiforgery token) or a refused session (sent to
 * sign in) stops the run: that one and the rest wait for the next. Other
 * accounts' Sightings are never sent. The offline copy is refreshed once after a run that sent any.
 */
export function sendWaitingSightings(accountId: string): Promise<number> {
  runFor = accountId;
  if (running) {
    again = true;
    return running;
  }
  running = (async () => {
    let sent = 0;
    do {
      again = false;
      sent += await exclusively(() => sendInOrder(runFor));
    } while (again);
    if (sent > 0) await refreshOfflineCopy(runFor);
    return sent;
  })().finally(() => {
    running = null;
  });
  return running;
}

/** Resolves once no run is sending Sightings. */
export async function sendingIdle(): Promise<void> {
  while (running) await running.catch(() => {});
}

const LOCK_NAME = "my-groceries-sighting-queue";

/** Runs `send` unless another tab is sending (a Web Lock, where the browser has them). */
async function exclusively(send: () => Promise<number>): Promise<number> {
  const locks = (globalThis.navigator as Navigator | undefined)?.locks;
  if (!locks) return send();
  return locks.request(LOCK_NAME, { ifAvailable: true }, (lock) => (lock ? send() : 0));
}

/** Answers that may well differ later: a timeout (408), too many requests (429), and a stale antiforgery token. */
const PASSING = new Set([408, 429]);

/**
 * The server refused this Sighting itself (a 4xx about what was sent), so sending it again as it is won't help.
 * Not a refused session (401), a passing answer, or a server failure (5xx).
 */
function isRefusal(e: unknown): e is ApiError {
  return (
    e instanceof ApiError && e.status >= 400 && e.status < 500 && e.status !== 401 && !PASSING.has(e.status) && !isAntiforgeryRejection(e)
  );
}

async function sendInOrder(accountId: string): Promise<number> {
  let sent = 0;
  while (!isSigningOut()) {
    const next = (await queuedFor(accountId)).find((e) => e.problem === null);
    if (!next) break;
    try {
      await recordOnServer(next.sighting);
    } catch (e) {
      if (isRefusal(e)) {
        await markNeedsAttention(next.seq, errorText(e));
        continue;
      }
      // No answer, a refused session or a passing failure (logged by api()): the rest wait for the next run.
      if (!isServerUnreachable(e) && !(e instanceof ApiError)) console.error("Sending a waiting Sighting failed", e);
      break;
    }
    await removeQueued(next.seq);
    sent++;
  }
  return sent;
}
