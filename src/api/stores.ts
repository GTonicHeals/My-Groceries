import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./client";
import { readChains, readStores } from "../features/offline/dataLayer";
import type { Chain, Store } from "./types";

const STORES = ["stores"] as const;
const CHAINS = ["chains"] as const;

export function useStores() {
  return useQuery({ queryKey: STORES, queryFn: readStores });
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
  return useQuery({ queryKey: CHAINS, queryFn: readChains });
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

/** A position to save with a Store. The only place the user's position is ever sent. */
export interface StorePosition {
  latitude: number;
  longitude: number;
}

/** Adds a Store at a position (the user is standing in it), so it is recognised next time. */
export function useAddStoreAt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (v: { name: string } & StorePosition) =>
      api<Store>("/stores", { method: "POST", body: { name: v.name, latitude: v.latitude, longitude: v.longitude } }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: STORES }),
  });
}

/** Sets where an existing Store is. */
export function useSetStorePosition() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (v: { id: number } & StorePosition) =>
      api<Store>(`/stores/${v.id}/position`, { method: "PUT", body: { latitude: v.latitude, longitude: v.longitude } }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: STORES }),
  });
}
