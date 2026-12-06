// Wire types of the JSON API. Property names match the server's contracts (server/MyGroceries.Api/Api/Contracts).

/** The signed-in account. `id` is stable; the offline copy is tagged with it. */
export interface Me {
  id: string;
  email: string;
}

/** How a Product's Unit price is counted. Fixed when the Product is created. */
export type Measure = "Weight" | "Volume" | "Count";

/**
 * One brand and size of a Product. `soldAs` is the Measure it is sold by (usually its Product's) and
 * `packageSize` is in that Measure's base unit (kg, L or each). `conversion` is how many of the Product's base
 * units one sold-as base unit is (1 each is 0.12 kg), for an Item sold differently; null when none is known.
 */
export interface Item {
  id: number;
  productId: number;
  name: string;
  brand: string | null;
  soldAs: Measure;
  packageSize: number;
  conversion: number | null;
  /** The barcode on the package (a UPC-A is stored as EAN-13); unique per account. */
  barcode: string | null;
}

/** An Item found by its barcode, with its Product. */
export interface ItemLookup {
  item: Item;
  product: { id: number; name: string; measure: Measure };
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
  soldAs: Measure;
  packageSize: number;
  conversion: number | null;
  barcode: string | null;
}

/**
 * What Open Food Facts suggests for a barcode. `size` is in the base unit of `measure` and present only when the
 * `quantity` text was one number and one known unit.
 */
export interface BarcodeSuggestion {
  name: string | null;
  brand: string | null;
  quantity: string | null;
  size: number | null;
  measure: Measure | null;
}

/** A grocery store the account has priced things at. Position is absent for a Store added by name. */
export interface Store {
  id: number;
  name: string;
  latitude: number | null;
  longitude: number | null;
  chainId: number | null;
}

/** A grocery brand (Maxi, IGA) that Stores optionally belong to. */
export interface Chain {
  id: number;
  name: string;
}

export type SightingSource = "Shelf" | "Receipt";

/** What a tag's price is per: the package, or a unit of weight or volume (a weighed good). */
export type PriceBasis = "Package" | "Kg" | "G" | "Lb" | "Oz" | "L" | "Ml" | "FlOz";

export type ConditionKind = "MultiBuy" | "Member";

/**
 * What a Special's price depends on. A MultiBuy has a `quantity` ("2 for $5": the Sighting's price is the
 * total); `text` is the tag's wording, always filled in by the server.
 */
export interface Condition {
  kind: ConditionKind;
  quantity: number | null;
  text: string;
}

/**
 * One Item's price at one Store on one date. `price` is the price exactly as printed (a MultiBuy's total) and
 * `basis` what it is per; `claimedRegularPrice` is the tag's "regular price" in the same basis. `unitPrice` is
 * derived by the server from the effective price (before tax, per kg, L or each of the Product's Measure),
 * null when it cannot be derived. `date` is a calendar date, "yyyy-MM-dd".
 */
export interface Sighting {
  id: string;
  itemId: number;
  itemName: string;
  storeId: number;
  storeName: string;
  date: string;
  price: number;
  basis: PriceBasis;
  isSpecial: boolean;
  condition: Condition | null;
  claimedRegularPrice: number | null;
  source: SightingSource;
  unitPrice: number | null;
}

/** What is entered to record or edit a Sighting. */
export interface SightingInput {
  itemId: number;
  storeId: number;
  date: string;
  price: number;
  basis: PriceBasis;
  isSpecial: boolean;
  /** Only on a Special. `text` may be blank: the server words it from the values. */
  condition: { kind: ConditionKind; quantity: number | null; text: string } | null;
  /** Only on a Special. */
  claimedRegularPrice: number | null;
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
  /** Where My Budget lives (an absolute http or https address); empty when the account doesn't use it. */
  myBudgetAddress: string;
  /** The My Budget category a Trip is sent to, by name; empty to leave it unselected. */
  myBudgetCategory: string;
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

/** Where a receipt is: waiting to be read, read, or not readable (try again or retake it); then confirmed into a Trip. */
export type ReceiptStatus = "Queued" | "Read" | "Failed" | "Confirmed";

/** A discount or member-price line printed under a receipt line; `amount` is negative for money off. */
export interface ReceiptAdjustment {
  kind: "Discount" | "MemberPrice";
  text: string | null;
  amount: number;
}

/** One bought line, as printed (its `text` is the Receipt name). */
export interface ReceiptLine {
  text: string;
  quantity: number | null;
  price: number | null;
  adjustment: ReceiptAdjustment | null;
}

/** What the Receipt reader read off the photo. Anything it could not make out is null. */
export interface ParsedReceipt {
  store: { name: string | null; address: string | null };
  /** YYYY-MM-DD. */
  date: string | null;
  lines: ReceiptLine[];
  subtotal: number | null;
  taxes: { name: string; amount: number }[];
  total: number | null;
  /** The number of articles the receipt prints, when it prints one. */
  itemCount: number | null;
}

/** An uploaded receipt photo. `problem` (Failed) is for the user; `parsed` is present once Read. */
export interface Receipt {
  id: number;
  status: ReceiptStatus;
  uploadedAt: string;
  /** The Store picked from GPS on the phone at upload, if any. */
  proposedStoreId: number | null;
  problem: string | null;
  parsed: ParsedReceipt | null;
}

/**
 * One receipt line to match, with `price`: what was paid for one (after its discount or member price, divided by
 * the quantity). `itemId` is the Item remembered for this text (its Receipt name) at the Store's Chain: the line is
 * auto-matched to it. Null when nothing is remembered. `basis` is what that Receipt name's price was per when last
 * confirmed (per kg for a weighed line); null with `itemId`.
 */
export interface ProposedLine {
  text: string;
  quantity: number | null;
  price: number | null;
  itemId: number | null;
  basis: PriceBasis | null;
}

/** One add-up check made: what the reading comes to, what the receipt prints, and `difference` (counted less printed). */
export interface AddUpResult {
  counted: number;
  printed: number;
  difference: number;
  matches: boolean;
}

/**
 * Whether a reading adds up to the receipt's own totals, as the server worked it out. A check is null when it could
 * not be made (an input was not read); `addsUp` is null when none could be.
 */
export interface AddUpCheck {
  /** The lines against the printed subtotal. */
  lines: AddUpResult | null;
  /** The subtotal plus taxes against the printed total. */
  total: AddUpResult | null;
  /** The articles read against the printed item count. */
  count: AddUpResult | null;
  addsUp: boolean | null;
}

/**
 * What confirming a read receipt would save, to start from (nothing is saved yet): the Store proposed from the
 * header or from GPS at upload (null: the user picks), the receipt's date and total, and its lines.
 */
export interface ReceiptProposal {
  storeId: number | null;
  /** YYYY-MM-DD. */
  date: string | null;
  subtotal: number | null;
  total: number | null;
  addUp: AddUpCheck;
  lines: ProposedLine[];
}

/** A receipt line matched to an Item: its position on the receipt, the price paid, and what it is per. */
export interface MatchedLine {
  line: number;
  itemId: number;
  price: number;
  basis: PriceBasis;
}

/** What the user confirms. Lines left out are skipped. */
export interface ReceiptConfirmation {
  storeId: number;
  /** YYYY-MM-DD. */
  date: string;
  total: number;
  lines: MatchedLine[];
}

/** One shopping visit to one Store, from a confirmed receipt. `total` includes taxes. */
export interface Trip {
  id: number;
  storeId: number;
  storeName: string;
  /** YYYY-MM-DD. */
  date: string;
  total: number;
  receiptId: number;
}
