import { useCallback, useEffect, useState } from "react";
import { onlineManager, useQueryClient } from "@tanstack/react-query";
import { useMe } from "../../api/account";
import { isServerUnreachable } from "../../api/client";
import { CUT_OFFS } from "../../api/cutOffs";
import { sendWaitingSightings } from "./sendSightings";
import { onQueueChange, queuedFor, type QueuedSighting } from "./sightingQueue";
import { accountOnPhone } from "./sync";

/** How often waiting Sightings are tried again while some wait. */
export const RETRY_INTERVAL_MS = 30_000;

/**
 * The signed-in account's waiting Sightings, in the order saved, kept current. With no network, those of the
 * account whose data is on the phone; while it is not yet known who is signed in, none.
 */
export function useWaitingSightings(): QueuedSighting[] {
  const me = useMe();
  const known = me.data?.id;
  const offline = me.isError && isServerUnreachable(me.error);
  const [entries, setEntries] = useState<QueuedSighting[]>([]);

  useEffect(() => {
    if (!known && !offline) {
      setEntries([]);
      return;
    }
    let latest = 0;
    const load = async () => {
      const load = ++latest;
      const accountId = known ?? (await accountOnPhone());
      const list = accountId ? await queuedFor(accountId) : [];
      if (load === latest) setEntries(list);
    };
    void load();
    const unsubscribe = onQueueChange(() => void load());
    return () => {
      latest = -1;
      unsubscribe();
    };
  }, [known, offline]);

  return entries;
}

/**
 * Sends the waiting Sightings while the app is open: when it opens (or after signing in) and the server says
 * who is signed in, when the phone comes back online, and every RETRY_INTERVAL_MS while `someWait` (some are
 * waiting that don't need attention), and after any other save gets through while some wait (the server is
 * evidently reachable again). Never while the browser says it is offline. With nobody known to be signed in yet, those moments ask the server again first. Returns
 * a way to send them now (after "Try again").
 */
export function useSightingQueueSync(someWait: boolean): () => void {
  const accountId = useMe().data?.id;
  const queryClient = useQueryClient();

  const send = useCallback(() => {
    // The browser says there is no network: wait for it to say it is back.
    if (!onlineManager.isOnline()) return;
    if (!accountId) return void queryClient.refetchQueries({ queryKey: ["me"] });
    void sendWaitingSightings(accountId).then((sent) => {
      if (sent === 0) return;
      void queryClient.invalidateQueries({ queryKey: ["sightings"] });
      void queryClient.invalidateQueries({ queryKey: CUT_OFFS });
    });
  }, [accountId, queryClient]);

  useEffect(() => {
    if (accountId) send();
  }, [accountId, send]);

  useEffect(() => {
    window.addEventListener("online", send);
    return () => window.removeEventListener("online", send);
  }, [send]);

  useEffect(() => {
    if (!someWait) return;
    const retry = setInterval(send, RETRY_INTERVAL_MS);
    const unsubscribe = queryClient.getMutationCache().subscribe((event) => {
      if (event.type === "updated" && event.action.type === "success") send();
    });
    return () => {
      clearInterval(retry);
      unsubscribe();
    };
  }, [someWait, send, queryClient]);

  return send;
}
