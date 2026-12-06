import { useQuery } from "@tanstack/react-query";
import { api } from "./client";
import type { CutOffs } from "./types";

/** Every cut-offs query; invalidate it when a Sighting or a setting changes the Verdict. */
export const CUT_OFFS = ["cut-offs"] as const;

/** A Product's cut-offs from the server; idle until there is a Product. */
export function useCutOffs(productId: number | undefined) {
  return useQuery({
    queryKey: [...CUT_OFFS, productId],
    queryFn: () => api<CutOffs>(`/products/${productId}/cut-offs`),
    enabled: productId !== undefined,
  });
}
