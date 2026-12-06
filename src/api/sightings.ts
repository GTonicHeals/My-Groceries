import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { recordOrQueueSighting } from "../features/offline/sendSightings";
import { api } from "./client";
import { CUT_OFFS } from "./cutOffs";
import type { Sighting, SightingInput } from "./types";

/** Every price-history query. */
export const SIGHTINGS = ["sightings"] as const;

/** A Product's Sightings, newest first, each with its Unit price. */
export function useProductSightings(productId: number) {
  return useQuery({
    queryKey: [...SIGHTINGS, productId],
    queryFn: () => api<Sighting[]>(`/products/${productId}/sightings`),
  });
}

/**
 * A mutation that refreshes every Sighting list and every Verdict's cut-offs afterwards. Only the Sighting
 * lists are waited for: a slow or failing cut-offs refresh must not hold up the save's own feedback.
 */
function useSightingMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CUT_OFFS });
      return queryClient.invalidateQueries({ queryKey: SIGHTINGS });
    },
  });
}

/**
 * Saves a new Sighting under the client-generated `sighting.id`; with no connection it waits on the phone under
 * that id instead, and the result is null. Sending the same id again (a retry) returns the Sighting already
 * saved instead of creating another. `itemName` and `storeName` are what the list of waiting Sightings shows.
 */
export const useRecordSighting = () =>
  useSightingMutation((v: { sighting: { id: string } & SightingInput; itemName: string; storeName: string }) =>
    recordOrQueueSighting(v),
  );

export const useUpdateSighting = () =>
  useSightingMutation((v: { id: string; input: SightingInput }) =>
    api<Sighting>(`/sightings/${v.id}`, { method: "PUT", body: v.input }),
  );

export const useDeleteSighting = () =>
  useSightingMutation((id: string) => api<void>(`/sightings/${id}`, { method: "DELETE" }));
