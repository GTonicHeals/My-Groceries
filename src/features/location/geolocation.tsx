import { createContext, useContext, type ReactNode } from "react";
import type { Fix } from "./detectStore";

export type LocationFailure = "denied" | "unavailable" | "timeout";

/** Why the phone's position could not be read. */
export class LocationError extends Error {
  constructor(readonly reason: LocationFailure) {
    super(reason);
  }
}

/**
 * Reads the phone's position once. The one seam to the device's GPS: the real adapter uses the browser, tests
 * inject a fake. Rejects with a LocationError.
 */
export interface Geolocator {
  getCurrentPosition(): Promise<Fix>;
}

const TIMEOUT_MS = 10_000;

/** One-shot, high accuracy, no watching: the position is read when asked and never followed. */
export const browserGeolocator: Geolocator = {
  getCurrentPosition: () =>
    new Promise<Fix>((resolve, reject) => {
      if (typeof navigator === "undefined" || !navigator.geolocation) return reject(new LocationError("unavailable"));
      navigator.geolocation.getCurrentPosition(
        (p) => resolve({ latitude: p.coords.latitude, longitude: p.coords.longitude, accuracy: p.coords.accuracy }),
        (e) => reject(new LocationError(e.code === e.PERMISSION_DENIED ? "denied" : e.code === e.TIMEOUT ? "timeout" : "unavailable")),
        { enableHighAccuracy: true, timeout: TIMEOUT_MS, maximumAge: 0 },
      );
    }),
};

const GeolocatorContext = createContext<Geolocator>(browserGeolocator);

export function GeolocatorProvider({ geolocator, children }: { geolocator: Geolocator; children: ReactNode }) {
  return <GeolocatorContext.Provider value={geolocator}>{children}</GeolocatorContext.Provider>;
}

export const useGeolocator = () => useContext(GeolocatorContext);
