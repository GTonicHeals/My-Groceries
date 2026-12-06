import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./client";
import { CUT_OFFS } from "./cutOffs";
import type { Settings } from "./types";

const SETTINGS = ["settings"] as const;

export function useSettings() {
  return useQuery({ queryKey: SETTINGS, queryFn: () => api<Settings>("/settings") });
}

/** The currency symbol to show before prices ("$" until the settings have loaded). */
export function useCurrencySymbol(): string {
  return useSettings().data?.currencySymbol ?? "$";
}

/** Saves the settings. The lookback window and Deal margin change every Verdict, so cut-offs are refetched. */
export function useSaveSettings() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (settings: Settings) => api<Settings>("/settings", { method: "PUT", body: settings }),
    onSuccess: async (saved) => {
      queryClient.setQueryData(SETTINGS, saved);
      await queryClient.invalidateQueries({ queryKey: CUT_OFFS });
    },
  });
}
