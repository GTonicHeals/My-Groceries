import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./client";
import type { Store } from "./types";

const STORES = ["stores"] as const;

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
