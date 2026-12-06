import { describe, expect, it } from "vitest";
import { storeFixture } from "../../test/sightingsApi";
import { detectStore, distanceMeters } from "./detectStore";

// 0.001 degrees of latitude is about 111 m.
const here = { latitude: 45.5, longitude: -73.6, accuracy: 20 };
const at = (id: number, dLat: number, dLng = 0) =>
  storeFixture({ id, name: `Store ${id}`, latitude: 45.5 + dLat, longitude: -73.6 + dLng });

describe("detectStore", () => {
  it("measures great-circle distance in metres", () => {
    // Montreal to Quebec City, about 233 km.
    const d = distanceMeters({ latitude: 45.5017, longitude: -73.5673 }, { latitude: 46.8139, longitude: -71.208 });
    expect(d).toBeGreaterThan(232_000);
    expect(d).toBeLessThan(235_000);
    expect(distanceMeters(here, here)).toBe(0);
  });

  it("picks the nearest Store within 150 m", () => {
    const stores = [at(1, 0.001), at(2, 0.0004), at(3, 0.0012)];

    expect(detectStore(stores, here)?.id).toBe(2);
  });

  it("picks nothing when every Store is farther than 150 m", () => {
    expect(detectStore([at(1, 0.002), at(2, 0, 0.003)], here)).toBeNull();
  });

  it("treats 150 m as the edge: just inside picks, just outside does not", () => {
    // 0.00134 degrees of latitude is about 149 m, 0.00137 about 152 m.
    expect(detectStore([at(1, 0.00134)], here)?.id).toBe(1);
    expect(detectStore([at(1, 0.00137)], here)).toBeNull();
  });

  it("never picks a Store without a position, even the only one", () => {
    expect(detectStore([storeFixture({ id: 1 })], here)).toBeNull();
    expect(detectStore([storeFixture({ id: 1 }), at(2, 0.001)], here)?.id).toBe(2);
  });

  it("picks nothing from a fix accurate only to more than 100 m", () => {
    const stores = [at(1, 0)];

    expect(detectStore(stores, { ...here, accuracy: 100 })?.id).toBe(1);
    expect(detectStore(stores, { ...here, accuracy: 100.5 })).toBeNull();
  });

  it("picks nothing from no Stores", () => {
    expect(detectStore([], here)).toBeNull();
  });
});
