import { useState } from "react";
import { useProducts } from "../../api/catalog";
import type { Item, PriceBasis, Product, ProposedLine } from "../../api/types";
import c from "../catalog/catalog.module.css";
import { usePriceDisplay } from "../pricing/usePriceDisplay";
import { basesFor, basisLabel } from "../verdict/unitPrice";
import s from "./receipts.module.css";

/**
 * A receipt line matched to an Item: the price paid (as typed) and what it is per. `auto` is set when the Item
 * came from the line's remembered Receipt name rather than from the user's search.
 */
export interface LineMatch {
  auto: boolean;
  item: Item;
  product: Product;
  price: string;
  basis: PriceBasis;
}

const quantity = new Intl.NumberFormat("en", { maximumFractionDigits: 3, useGrouping: false });

/** A line whose quantity is not a whole number was weighed (1.234 kg of bananas), so its price is per kg or L. */
const weighed = (line: ProposedLine) => line.quantity !== null && !Number.isInteger(line.quantity);

/**
 * What a line's price is per until the user says: per kg or L for a weighed line, by the Measure the Item is sold
 * by (or its Product's, for an Item sold each but counted by weight); otherwise per package.
 */
export function defaultBasis(line: ProposedLine, product: Product, item: Item): PriceBasis {
  if (!weighed(line)) return "Package";
  const measure = item.soldAs !== "Count" ? item.soldAs : product.measure;
  return measure === "Weight" ? "Kg" : measure === "Volume" ? "L" : "Package";
}

interface ReceiptLineMatchProps {
  line: ProposedLine;
  match: LineMatch | null;
  onChange(match: LineMatch | null): void;
}

/**
 * One receipt line: unmatched (skipped) until the user finds its Item by search; then the price paid, starting
 * from the proposal's, and its basis (a package, or a weight or volume unit for a weighed line), or Skip again.
 */
export function ReceiptLineMatch({ line, match, onChange }: ReceiptLineMatchProps) {
  const { money } = usePriceDisplay();
  const [search, setSearch] = useState("");
  const products = useProducts(search);
  const searching = search.trim().length > 0;
  const choices = searching ? (products.data ?? []).flatMap((product) => product.items.map((item) => ({ item, product }))) : [];

  const choose = (item: Item, product: Product) => {
    onChange({ item, product, price: line.price === null ? "" : String(line.price), basis: defaultBasis(line, product, item), auto: false });
    setSearch("");
  };

  return (
    <fieldset className={s.line}>
      <legend className={s.lineText}>{line.text}</legend>
      <span className={c.meta}>
        {line.quantity === null ? "Quantity not read" : `Qty ${quantity.format(line.quantity)}`}
        {line.price !== null && ` · ${money(line.price)} ${weighed(line) ? "per unit weighed" : "each"}`}
      </span>
      {match ? (
        <>
          <div className={s.chosen}>
            <span>
              <strong>{match.item.name}</strong> <span className={c.hint}>({match.product.name})</span>
              {match.auto && <span className={s.auto}> Matched automatically</span>}
            </span>
            <button type="button" className={c.secondary} onClick={() => onChange(null)}>
              Skip
            </button>
          </div>
          <div className={s.linePrice}>
            <label className={c.field}>
              Price paid
              <input
                type="number"
                inputMode="decimal"
                min="0"
                step="0.01"
                value={match.price}
                onChange={(e) => onChange({ ...match, price: e.target.value })}
              />
            </label>
            <label className={c.field}>
              Per
              <select value={match.basis} onChange={(e) => onChange({ ...match, basis: e.target.value as PriceBasis })}>
                {basesFor(match.product.measure, match.item.soldAs).map((basis) => (
                  <option key={basis} value={basis}>
                    {basisLabel(basis)}
                  </option>
                ))}
              </select>
            </label>
          </div>
        </>
      ) : (
        <>
          <span className={s.skipped}>Skipped</span>
          <label className={c.field}>
            Find an Item
            <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name or brand" />
          </label>
          {searching && choices.length === 0 && !products.isFetching && <p className={c.hint}>No Item matches.</p>}
          {choices.length > 0 && (
            <ul className={s.results}>
              {choices.map(({ item, product }) => (
                <li key={item.id}>
                  <button type="button" className={s.result} onClick={() => choose(item, product)}>
                    {item.name}
                    <span className={c.meta}>{product.name}</span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </fieldset>
  );
}
