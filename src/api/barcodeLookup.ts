import { useQuery } from "@tanstack/react-query";
import { api } from "./client";
import type { BarcodeSuggestion } from "./types";

/**
 * Suggestions for an unknown barcode (null when there are none). A failed lookup is the same as none: the user
 * simply types the Item, so nothing is retried and no error is raised.
 */
export function useBarcodeSuggestions(barcode: string) {
  return useQuery({
    queryKey: ["barcode-lookup", barcode],
    queryFn: async () => (await api<BarcodeSuggestion | undefined>(`/barcode-lookup/${encodeURIComponent(barcode)}`)) ?? null,
    retry: false,
    staleTime: Infinity,
  });
}
