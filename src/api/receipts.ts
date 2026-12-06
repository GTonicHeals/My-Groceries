import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, readFromServer } from "./client";
import type { Receipt } from "./types";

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

/** Deletes a receipt and its photo. */
export function useDeleteReceipt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => api<void>(`/receipts/${id}`, { method: "DELETE" }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: RECEIPTS }),
  });
}
