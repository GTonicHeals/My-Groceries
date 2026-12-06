import { describe, expect, it } from "vitest";
import { MAX_PHOTO_EDGE, fitWithin } from "./downsizePhoto";

describe("Downsizing a receipt photo", () => {
  it("brings the long edge of a tall photo down to 2000 px, keeping its shape", () => {
    expect(fitWithin(3024, 4032, MAX_PHOTO_EDGE)).toEqual({ width: 1500, height: 2000 });
  });

  it("brings the long edge of a wide photo down to 2000 px", () => {
    expect(fitWithin(4000, 3000, MAX_PHOTO_EDGE)).toEqual({ width: 2000, height: 1500 });
  });

  it("never enlarges a photo that is already small enough", () => {
    expect(fitWithin(1200, 1600, MAX_PHOTO_EDGE)).toEqual({ width: 1200, height: 1600 });
  });
});
