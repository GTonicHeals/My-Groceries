import { useEffect, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useMe } from "../../api/account";
import { isServerUnreachable } from "../../api/client";
import { statusReporter } from "./status";
import { refreshOfflineCopy, usableOfflineCopy } from "./sync";

/**
 * Keeps the offline copy current while the app is open: refreshed when the app opens online (the server says
 * who is signed in) and after each successful write. Opened with the server unreachable, the app says from the
 * start that it shows the saved copy.
 */
export function useOfflineCopySync(): void {
  const me = useMe();
  const queryClient = useQueryClient();
  const accountId = me.data?.id;
  const unreachable = me.isError && isServerUnreachable(me.error);

  useEffect(() => {
    if (!accountId) return;
    void refreshOfflineCopy(accountId);
    return queryClient.getMutationCache().subscribe((event) => {
      if (event.type === "updated" && event.action.type === "success") void refreshOfflineCopy(accountId);
    });
  }, [accountId, queryClient]);

  useEffect(() => {
    if (!unreachable) return;
    let current = true;
    const status = statusReporter();
    void usableOfflineCopy().then((copy) => {
      if (current && copy) status.showingOfflineCopy(copy.savedAt);
    });
    return () => {
      current = false;
    };
  }, [unreachable]);
}

/** While `unreachable`: whether the phone has no offline copy the screens could show (false until known). */
export function useNoOfflineCopy(unreachable: boolean): boolean {
  const [none, setNone] = useState(false);
  useEffect(() => {
    if (!unreachable) return setNone(false);
    let current = true;
    void usableOfflineCopy().then((copy) => {
      if (current) setNone(copy === undefined);
    });
    return () => {
      current = false;
    };
  }, [unreachable]);
  return none;
}
