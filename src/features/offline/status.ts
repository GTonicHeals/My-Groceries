import { useSyncExternalStore } from "react";

// Whether what the screens show came from the offline copy: the copy's save time while it does, else null.
let savedAt: string | null = null;
// Bumped by a reset, so a read that began before it cannot report afterwards.
let epoch = 0;
const listeners = new Set<() => void>();

function set(next: string | null) {
  if (next === savedAt) return;
  savedAt = next;
  for (const listener of listeners) listener();
}

/** How one read reports where its answer came from. A report after a reset that followed its start is dropped. */
export function statusReporter() {
  const began = epoch;
  return {
    /** The read fell back to the offline copy saved at `copySavedAt`. */
    showingOfflineCopy: (copySavedAt: string) => began === epoch && set(copySavedAt),
    /** The server answered the read. */
    showingServerData: () => began === epoch && set(null),
  };
}

/** Clears the indicator and ignores reads already under way (the account signed out, or a test ended). */
export function resetOfflineStatus(): void {
  epoch++;
  set(null);
}

/** When the offline copy being shown was saved (ISO 8601), or null while the server answers. */
export function useOfflineCopyShown(): string | null {
  return useSyncExternalStore(
    (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    () => savedAt,
  );
}
