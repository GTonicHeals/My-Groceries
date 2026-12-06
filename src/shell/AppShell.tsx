import { useState, type ReactNode } from "react";
import { Link } from "react-router";
import { signOut } from "../api/account";
import { ApiError } from "../api/client";
import { OfflineIndicator } from "../features/offline/OfflineIndicator";
import { useOfflineCopySync } from "../features/offline/useOfflineCopySync";
import s from "./AppShell.module.css";

/**
 * The frame around every signed-in screen: the app name (home link), Sign out, and whether the screens show the
 * offline copy. It keeps that copy current while the app is open.
 */
export function AppShell({ children }: { children: ReactNode }) {
  useOfflineCopySync();
  const [signingOut, setSigningOut] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const onSignOut = () => {
    setSigningOut(true);
    setError(null);
    signOut().catch((e: unknown) => {
      console.error("Sign out failed", e);
      setError(e instanceof ApiError && e.userMessage ? e.userMessage : "Signing out failed. Please try again.");
      setSigningOut(false);
    });
  };

  return (
    <>
      <header className={s.top}>
        <Link to="/" className={s.brand}>
          My Groceries
        </Link>
        <button type="button" className={s.signOut} onClick={onSignOut} disabled={signingOut}>
          Sign out
        </button>
      </header>
      <OfflineIndicator />
      {error && (
        <p className={s.error} role="alert">
          {error}
        </p>
      )}
      <main className={s.main}>{children}</main>
    </>
  );
}
