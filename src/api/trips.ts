import { useQuery } from "@tanstack/react-query";
import { readFromServer } from "./client";
import type { Trip } from "./types";

/** Every Trip query; a confirmed receipt adds a Trip. */
export const TRIPS = ["trips"] as const;

/** The account's Trips, newest first; not read while `enabled` is false. */
export function useTrips(enabled = true) {
  return useQuery({ queryKey: TRIPS, queryFn: () => readFromServer<Trip[]>("/trips"), enabled });
}
