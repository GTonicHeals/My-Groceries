import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./client";
import type { Chain, Store } from "./types";

const STORES = ["stores"] as const;
const CHAINS = ["chains"] as const;

export function useStores() {
  return useQuery({ queryKey: STORES, queryFn: () => api<Store[]>("/stores") });
}

/** Adds a Store by name. */
export function useAddStore() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (name: string) => api<Store>("/stores", { method: "POST", body: { name } }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: STORES }),
  });
}

/** Renames a Store and sets its Chain (null for none). */
export function useUpdateStore() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (v: { id: number; name: string; chainId: number | null }) =>
      api<Store>(`/stores/${v.id}`, { method: "PUT", body: { name: v.name, chainId: v.chainId } }),
    // A Sighting shows its Store's name.
    onSuccess: () => Promise.all([queryClient.invalidateQueries({ queryKey: STORES }), queryClient.invalidateQueries({ queryKey: ["sightings"] })]),
  });
}

/** Removes a Store; the server refuses (409) while it has Sightings. */
export function useDeleteStore() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => api<void>(`/stores/${id}`, { method: "DELETE" }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: STORES }),
  });
}

export function useChains() {
  return useQuery({ queryKey: CHAINS, queryFn: () => api<Chain[]>("/chains") });
}

export function useAddChain() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (name: string) => api<Chain>("/chains", { method: "POST", body: { name } }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: CHAINS }),
  });
}

export function useRenameChain() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (v: { id: number; name: string }) => api<Chain>(`/chains/${v.id}`, { method: "PUT", body: { name: v.name } }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: CHAINS }),
  });
}

/** Removes a Chain; its Stores stay, without a Chain. */
export function useDeleteChain() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => api<void>(`/chains/${id}`, { method: "DELETE" }),
    onSuccess: () => Promise.all([queryClient.invalidateQueries({ queryKey: CHAINS }), queryClient.invalidateQueries({ queryKey: STORES })]),
  });
}
