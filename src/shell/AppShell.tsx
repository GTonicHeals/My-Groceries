import { useState, type ReactNode } from "react";
import { Link } from "react-router";
import { signOut } from "../api/account";
import { ApiError } from "../api/client";
import { OfflineIndicator } from "../features/offline/OfflineIndicator";
import { WaitingSightings } from "../features/offline/WaitingSightings";
import { useOfflineCopySync } from "../features/offline/useOfflineCopySync";
import { useSightingQueueSync, useWaitingSightings } from "../features/offline/useSightingQueue";
import { waitingOnPhone } from "../features/offline/sync";
import { ConfirmDialog } from "../ui/ConfirmDialog";
import s from "./AppShell.module.css";

const discardWarning = (count: number) =>
  count === 1
    ? "1 Sighting hasn't been sent; signing out discards it"
    : `${count} Sightings haven't been sent; signing out discards them`;

/**
 * The frame around every signed-in screen: the app name (home link), Sign out, whether the screens show the
 * offline copy, and the Sightings waiting to be sent. It keeps that copy current and sends those Sightings while
 * the app is open.
 */
export function AppShell({ children }: { children: ReactNode }) {
  useOfflineCopySync();
  const waiting = useWaitingSightings();
  const sendWaiting = useSightingQueueSync(waiting.some((e) => e.problem === null));
  const [signingOut, setSigningOut] = useState(false);
  // How many waiting Sightings signing out would discard, while asking whether to.
  const [discarding, setDiscarding] = useState(0);
  const [error, setError] = useState<string | null>(null);

  const leave = () => {
    setDiscarding(0);
    setSigningOut(true);
    setError(null);
    signOut().catch((e: unknown) => {
      console.error("Sign out failed", e);
      setError(e instanceof ApiError && e.userMessage ? e.userMessage : "Signing out failed. Please try again.");
      setSigningOut(false);
    });
  };
  // Waiting Sightings are wiped with the rest: say so first.
  const onSignOut = async () => {
    const count = await waitingOnPhone();
    if (count > 0) setDiscarding(count);
    else leave();
  };

  return (
    <>
      <header className={s.top}>
        <Link to="/" className={s.brand}>
          My Groceries
        </Link>
        <button type="button" className={s.signOut} onClick={() => void onSignOut()} disabled={signingOut}>
          Sign out
        </button>
      </header>
      <OfflineIndicator />
      <WaitingSightings entries={waiting} onTryAgain={sendWaiting} />
      {error && (
        <p className={s.error} role="alert">
          {error}
        </p>
      )}
      <main className={s.main}>{children}</main>
      <ConfirmDialog
        open={discarding > 0}
        title="Sign out?"
        message={discardWarning(discarding)}
        confirmLabel="Sign out anyway"
        onConfirm={leave}
        onCancel={() => setDiscarding(0)}
      />
    </>
  );
}
