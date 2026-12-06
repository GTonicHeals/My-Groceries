import type { ConditionKind, Item, Measure, PriceBasis, Sighting, SightingInput } from "../../api/types";
import { basesFor, deriveUnitPrice, effectivePrice } from "../verdict/unitPrice";

/** What the shared tag fields hold while they are being filled in: everything as typed. */
export interface TagFields {
  date: string;
  price: string;
  basis: PriceBasis;
  isSpecial: boolean;
  /** "" for no Condition. */
  condition: "" | ConditionKind;
  quantity: string;
  /** Blank: the server words the Condition from its values. */
  conditionText: string;
  claimedRegularPrice: string;
}

export function emptyTag(date: string): TagFields {
  return { date, price: "", basis: "Package", isSpecial: false, condition: "", quantity: "", conditionText: "", claimedRegularPrice: "" };
}

export function tagFromSighting(s: Sighting): TagFields {
  return {
    date: s.date,
    price: String(s.price),
    basis: s.basis,
    isSpecial: s.isSpecial,
    condition: s.condition?.kind ?? "",
    quantity: s.condition?.quantity != null ? String(s.condition.quantity) : "",
    conditionText: s.condition?.text ?? "",
    claimedRegularPrice: s.claimedRegularPrice === null ? "" : String(s.claimedRegularPrice),
  };
}

/** The basis to keep when the Item may have changed: the same one if it still fits, else the package. */
export function basisFitting(basis: PriceBasis, measure: Measure | undefined, soldAs?: Measure): PriceBasis {
  return basesFor(measure, soldAs).includes(basis) ? basis : "Package";
}

export type ParsedTag =
  | { ok: false; problem: string }
  | { ok: true; input: Omit<SightingInput, "itemId" | "storeId">; price: number; quantity: number | undefined; claimed: number | null };

const positive = (text: string) => (text.trim() && Number(text) > 0 ? Number(text) : null);

/** Reads the typed fields: the first thing wrong, or the numbers and the request body. */
export function parseTag(f: TagFields): ParsedTag {
  if (!f.date) return { ok: false, problem: "Choose a date." };
  const price = positive(f.price);
  if (price === null) return { ok: false, problem: "Enter a price above zero." };
  const multiBuy = f.isSpecial && f.condition === "MultiBuy";
  const quantity = multiBuy ? Number(f.quantity) : undefined;
  if (multiBuy && !(f.quantity.trim() && Number.isInteger(quantity) && quantity! >= 2))
    return { ok: false, problem: "Enter how many a MultiBuy needs, a whole number from 2." };
  const claimed = f.isSpecial && f.claimedRegularPrice.trim() ? positive(f.claimedRegularPrice) : null;
  if (f.isSpecial && f.claimedRegularPrice.trim() && claimed === null)
    return { ok: false, problem: "Enter the regular price above zero, or leave it blank." };
  return {
    ok: true,
    price,
    quantity,
    claimed,
    input: {
      date: f.date,
      price,
      basis: multiBuy ? "Package" : f.basis,
      isSpecial: f.isSpecial,
      condition: f.isSpecial && f.condition ? { kind: f.condition, quantity: quantity ?? null, text: f.conditionText.trim() } : null,
      claimedRegularPrice: claimed,
    },
  };
}

/** The Unit price of the tag as typed, or null while it cannot be told. The only derivation is `deriveUnitPrice`. */
export function unitPriceOf(f: TagFields, item: Item, productMeasure: Measure): number | null {
  const parsed = parseTag(f);
  return parsed.ok
    ? deriveUnitPrice({
        price: parsed.price,
        packageSize: item.packageSize,
        productMeasure,
        soldAs: item.soldAs,
        conversion: item.conversion,
        basis: parsed.input.basis,
        quantity: parsed.quantity,
      })
    : null;
}

/** The Condition's wording as the server will keep it: what was typed, else the default for its values. */
export function conditionWording(f: TagFields, conditionAmount: (value: number) => string): string {
  if (f.conditionText.trim()) return f.conditionText.trim();
  if (f.condition === "Member") return "Member price";
  return `${f.quantity} for ${conditionAmount(Number(f.price))}`;
}

/** The effective price of the tag as typed (a MultiBuy's total per package), for comparing with a claimed regular price. */
export function effectivePriceOf(parsed: Extract<ParsedTag, { ok: true }>): number {
  return effectivePrice(parsed.price, parsed.quantity);
}
