import { useQuery } from "@tanstack/react-query";
import { api, ApiError, getCsrfToken } from "./client";
import type { Me } from "./types";

export function useMe() {
  return useQuery({ queryKey: ["me"], queryFn: () => api<Me>("/me") });
}

export const SIGN_IN_PATH = "/Account/Login";

/** Signs out on the server (the antiforgery token as a form field), then leaves for the sign-in page. */
export async function signOut(): Promise<void> {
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
  window.location.assign(SIGN_IN_PATH);
}
