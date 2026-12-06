import type { Me, Settings } from "../api/types";

/** Builders for API responses. Override only what a test cares about. */
export function meFixture(overrides: Partial<Me> = {}): Me {
  return { id: "account-1", email: "sam@example.test", ...overrides };
}

export function settingsFixture(overrides: Partial<Settings> = {}): Settings {
  return { currencySymbol: "$", displayUnits: "Metric", lookbackDays: 180, dealMarginPercent: 10, myBudgetAddress: "", myBudgetCategory: "", ...overrides };
}
