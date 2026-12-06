import { useQuery } from "@tanstack/react-query";
import { api } from "./client";
import type { Settings } from "./types";

/** The currency symbol to show before prices ("$" until the settings have loaded). */
export function useCurrencySymbol(): string {
  const settings = useQuery({ queryKey: ["settings"], queryFn: () => api<Settings>("/settings") });
  return settings.data?.currencySymbol ?? "$";
}
