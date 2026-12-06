import type { Fix } from "../features/location/detectStore";
import { LocationError, type Geolocator, type LocationFailure } from "../features/location/geolocation";

/**
 * A stand-in for the phone's GPS: it answers with `fix`, or fails with `failWith`. `reads` counts how many times
 * the position was read.
 */
export function fakeGeolocation({ fix, failWith }: { fix?: Fix; failWith?: LocationFailure } = {}) {
  let reads = 0;
  const geolocator: Geolocator = {
    async getCurrentPosition() {
      reads++;
      if (failWith || !fix) throw new LocationError(failWith ?? "unavailable");
      return fix;
    },
  };
  return {
    geolocator,
    get reads() {
      return reads;
    },
  };
}
