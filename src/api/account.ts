import { useQuery } from "@tanstack/react-query";
import { stayedSignedIn, wipeAccountFromPhone } from "../features/offline/sync";
import { api, ApiError, getCsrfToken } from "./client";
import type { Me } from "./types";

export function useMe() {
  return useQuery({ queryKey: ["me"], queryFn: () => api<Me>("/me") });
}

const SIGN_IN_PATH = "/Account/Login";

/**
 * Signing out on purpose: first wipes the account's offline copy and waiting Sightings from the phone (a shared
 * phone keeps nothing of it), then signs out on the server and leaves for the sign-in page. An expired session
 * never comes here, so it keeps both.
 */
export async function signOut(): Promise<void> {
  await wipeAccountFromPhone();
  try {
    await signOutOnServer();
  } catch (e) {
    stayedSignedIn();
    throw e;
  }
  window.location.assign(SIGN_IN_PATH);
}

/** Signs out on the server, the antiforgery token as a form field. */
async function signOutOnServer(): Promise<void> {
  const token = await getCsrfToken();
  const res = await fetch("/Account/Logout", {
    method: "POST",
    credentials: "same-origin",
    body: new URLSearchParams({ __RequestVerificationToken: token, returnUrl: SIGN_IN_PATH }),
    // Success is a redirect to the sign-in page; there is no need to fetch that page here.
    redirect: "manual",
  });
  // Browsers report a manual redirect as an opaque response with status 0.
  const redirected = res.type === "opaqueredirect" || (res.status >= 300 && res.status < 400);
  if (!res.ok && !redirected) throw new ApiError(res.status, "Signing out failed. Please try again.");
}
