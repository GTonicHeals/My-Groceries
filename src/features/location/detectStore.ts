import type { Store } from "../../api/types";

/** A Store this close (metres) to the phone's position is "the Store you are standing in". */
export const DETECT_RADIUS_METERS = 150;
/** A fix reporting a worse accuracy (metres) than this is too rough to tell Stores apart. */
export const MAX_ACCURACY_METERS = 100;

export interface Fix {
  latitude: number;
  longitude: number;
  /** The radius (metres) the device says the position is good to. */
  accuracy: number;
}

const EARTH_RADIUS_METERS = 6_371_000;
const radians = (degrees: number) => (degrees * Math.PI) / 180;

/** Great-circle distance in metres between two positions (haversine). */
export function distanceMeters(a: { latitude: number; longitude: number }, b: { latitude: number; longitude: number }): number {
  const dLat = radians(b.latitude - a.latitude);
  const dLng = radians(b.longitude - a.longitude);
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(radians(a.latitude)) * Math.cos(radians(b.latitude)) * Math.sin(dLng / 2) ** 2;
  return 2 * EARTH_RADIUS_METERS * Math.asin(Math.min(1, Math.sqrt(h)));
}

export const isAccurate = (fix: Fix) => fix.accuracy <= MAX_ACCURACY_METERS;

/**
 * The nearest Store with a position within DETECT_RADIUS_METERS of `fix`, or null. Stores without a position are
 * never picked, and an inaccurate fix picks nothing. Pure: the Store list can come from anywhere.
 */
export function detectStore(stores: readonly Store[], fix: Fix): Store | null {
  if (!isAccurate(fix)) return null;
  let best: Store | null = null;
  let bestDistance = Infinity;
  for (const store of stores) {
    if (store.latitude === null || store.longitude === null) continue;
    const d = distanceMeters(fix, { latitude: store.latitude, longitude: store.longitude });
    if (d <= DETECT_RADIUS_METERS && d < bestDistance) {
      best = store;
      bestDistance = d;
    }
  }
  return best;
}
