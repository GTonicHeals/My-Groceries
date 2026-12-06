import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, readFromServer } from "./client";
import { CUT_OFFS } from "./cutOffs";
import { SIGHTINGS } from "./sightings";
import { TRIPS } from "./trips";
import type { Receipt, ReceiptConfirmation, ReceiptProposal, Trip } from "./types";

const RECEIPTS = ["receipts"] as const;
const AVAILABILITY = ["receipts", "availability"] as const;

/** How often the list is refreshed while a receipt is still being read. */
export const RECEIPT_POLL_MS = 3000;

/** Whether this server reads receipts (it has a receipt reader). Receipts are hidden when it doesn't. */
export function useReceiptAvailability() {
  return useQuery({
    queryKey: AVAILABILITY,
    queryFn: () => readFromServer<{ available: boolean }>("/receipts/availability"),
    staleTime: Infinity,
  });
}

/** The account's receipts, newest first, refreshed every RECEIPT_POLL_MS while any is still Queued. */
export function useReceipts() {
  return useQuery({
    queryKey: RECEIPTS,
    queryFn: () => readFromServer<Receipt[]>("/receipts"),
    refetchInterval: (query) => (query.state.data?.some((r) => r.status === "Queued") ? RECEIPT_POLL_MS : false),
  });
}

/**
 * Uploads a receipt photo to be read in the background. `proposedStoreId` is the Store picked from GPS on the
 * phone; the position itself is never sent.
 */
export function useUploadReceipt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ photo, proposedStoreId }: { photo: Blob; proposedStoreId: number | null }) => {
      const form = new FormData();
      form.append("photo", photo, "receipt.jpg");
      if (proposedStoreId !== null) form.append("proposedStoreId", String(proposedStoreId));
      return api<Receipt>("/receipts", { method: "POST", body: form });
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: RECEIPTS }),
  });
}

/** Reads a receipt that couldn't be read again (it doesn't count against the daily limit). */
export function useTryReceiptAgain() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => api<Receipt>(`/receipts/${id}/try-again`, { method: "POST" }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: RECEIPTS }),
  });
}

/** One receipt. */
export function useReceipt(id: number) {
  return useQuery({ queryKey: [...RECEIPTS, id], queryFn: () => readFromServer<Receipt>(`/receipts/${id}`) });
}

/**
 * What confirming a read receipt would save, to start the confirmation from. Reading it saves nothing. With
 * `storeId` (the Store the user chose), lines are auto-matched by that Store's Chain's Receipt names.
 */
export function useReceiptProposal(id: number, enabled: boolean, storeId?: number) {
  return useQuery({
    queryKey: [...RECEIPTS, id, "proposal", storeId ?? null],
    queryFn: () => readFromServer<ReceiptProposal>(`/receipts/${id}/proposal${storeId === undefined ? "" : `?storeId=${storeId}`}`),
    enabled,
    // The user's edits start from it: never swap it under them.
    staleTime: Infinity,
  });
}

/**
 * Confirms a read receipt into a Trip, in one write: the Trip, a Receipt Sighting per matched line (replacing
 * that day's Shelf Sightings of the Item at the Store), the receipt marked Confirmed and its photo deleted.
 */
export function useConfirmReceipt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, confirmation }: { id: number; confirmation: ReceiptConfirmation }) =>
      api<Trip>(`/receipts/${id}/confirm`, { method: "POST", body: confirmation }),
    // New history changes price histories and Verdicts too.
    onSuccess: () =>
      Promise.all(
        [RECEIPTS, TRIPS, SIGHTINGS, CUT_OFFS].map((queryKey) => queryClient.invalidateQueries({ queryKey })),
      ),
  });
}

/** Deletes a receipt and its photo. */
export function useDeleteReceipt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => api<void>(`/receipts/${id}`, { method: "DELETE" }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: RECEIPTS }),
  });
}
