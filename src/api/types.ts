// Wire types of the JSON API. Property names match the server's contracts (server/MyGroceries.Api/Api/Contracts).

/** The signed-in account. */
export interface Me {
  email: string;
}

/** How a Product's Unit price is counted. Fixed when the Product is created. */
export type Measure = "Weight" | "Volume" | "Count";

/** One brand and size of a Product. `packageSize` is in the Product's base unit (kg, L or each). */
export interface Item {
  id: number;
  productId: number;
  name: string;
  brand: string | null;
  packageSize: number;
}

export interface Product {
  id: number;
  name: string;
  measure: Measure;
  items: Item[];
}

/** The body of an Item create or edit. */
export interface ItemInput {
  name: string;
  brand: string | null;
  packageSize: number;
}

/** A grocery store the account has priced things at. Position is absent for a Store added by name. */
export interface Store {
  id: number;
  name: string;
  latitude: number | null;
  longitude: number | null;
}

export type SightingSource = "Shelf" | "Receipt";

/**
 * One Item's price at one Store on one date. `price` is the package price entered; `unitPrice` is derived by
 * the server (before tax, per kg, L or each of the Product's Measure), null when it cannot be derived.
 * `date` is a calendar date, "yyyy-MM-dd".
 */
export interface Sighting {
  id: string;
  itemId: number;
  itemName: string;
  storeId: number;
  storeName: string;
  date: string;
  price: number;
  isSpecial: boolean;
  source: SightingSource;
  unitPrice: number | null;
}

/** What is entered to record or edit a Sighting. */
export interface SightingInput {
  itemId: number;
  storeId: number;
  date: string;
  price: number;
  isSpecial: boolean;
}

export type DisplayUnits = "Metric" | "US";

/** The account's settings. */
export interface Settings {
  currencySymbol: string;
  displayUnits: DisplayUnits;
  /** How far back Sightings count towards a Verdict, in days. */
  lookbackDays: number;
  /** How far below the Typical price a Unit price must be to be a Deal, in percent. */
  dealMarginPercent: number;
}

/**
 * What the server works out for a Product so the phone can give a Verdict by comparing: all Unit prices, per
 * kg, L or each, before tax. Values are null while no Sighting is in the window. Status is
 * `NotEnoughHistory` below three Sightings with a Unit price.
 */
export interface CutOffs {
  productId: number;
  status: "Ready" | "NotEnoughHistory";
  sightingCount: number;
  bestPriceAtOrBelow: number | null;
  bestPriceSeenAt: { storeName: string; date: string } | null;
  typicalPrice: number | null;
  dealBelow: number | null;
  plausibleRange: { low: number; high: number } | null;
}
