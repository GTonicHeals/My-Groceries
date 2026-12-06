import type { Me } from "../api/types";

/** Builders for API responses. Override only what a test cares about. */
export function meFixture(overrides: Partial<Me> = {}): Me {
  return { email: "sam@example.test", ...overrides };
}
