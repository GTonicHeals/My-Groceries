import type { Trip } from "../../api/types";

/** My Budget's Activity page, relative to the address it is served from. */
const ACTIVITY = "/activity";

/**
 * The link that opens My Budget's add-transaction dialog prefilled with a Trip: the Trip total, its date, the
 * Groceries category (when the account named one) and the Store's name as the note. `null` when the account has
 * not entered a usable My Budget address, so no link is shown. The address may carry a sub-path (My Budget can be
 * served under one) and a trailing slash.
 */
export function myBudgetLink(address: string, category: string, trip: Trip): string | null {
  let url: URL;
  try {
    url = new URL(address.trim());
  } catch {
    return null;
  }
  if (url.protocol !== "http:" && url.protocol !== "https:") return null;

  const params = new URLSearchParams({ add: "1", amount: trip.total.toFixed(2), date: trip.date });
  if (category.trim()) params.set("category", category.trim());
  params.set("note", trip.storeName);

  url.pathname = url.pathname.replace(/\/+$/, "") + ACTIVITY;
  url.search = params.toString();
  url.hash = "";
  return url.toString();
}
