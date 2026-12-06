import type { ConditionKind, Measure, PriceBasis } from "../../api/types";
import c from "../catalog/catalog.module.css";
import { basesFor, basisLabel } from "../verdict/unitPrice";
import s from "./sightings.module.css";
import type { TagFields } from "./tagFields";

interface TagFieldsFormProps {
  value: TagFields;
  onChange(next: TagFields): void;
  /** The Measure of the chosen Product, which decides what a tag can be priced per. Unknown: only per package. */
  measure: Measure | undefined;
  /** The Measure the chosen Item is sold by when it differs from the Product's: its weight or volume units fit too. */
  soldAs?: Measure;
  currency: string;
}

/**
 * The fields that describe a tag as it is printed, shared by recording a price and editing one: date, price
 * and what it is per, Special with its Condition and the claimed regular price.
 */
export function TagFieldsForm({ value, onChange, measure, soldAs, currency }: TagFieldsFormProps) {
  const set = (changes: Partial<TagFields>) => onChange({ ...value, ...changes });
  const multiBuy = value.isSpecial && value.condition === "MultiBuy";

  return (
    <div className={s.fields}>
      <label className={c.field}>
        Date
        <input type="date" value={value.date} onChange={(e) => set({ date: e.target.value })} />
      </label>
      <label className={c.field}>
        Price on the tag
        <input
          type="number"
          inputMode="decimal"
          min="0"
          step="0.01"
          value={value.price}
          onChange={(e) => set({ price: e.target.value })}
          placeholder={multiBuy ? `${currency} total, before tax` : `${currency} as printed, before tax`}
        />
      </label>
      <label className={c.field}>
        Price per
        <select
          value={multiBuy ? "Package" : value.basis}
          disabled={multiBuy}
          onChange={(e) => set({ basis: e.target.value as PriceBasis })}
        >
          {basesFor(measure, soldAs).map((basis) => (
            <option key={basis} value={basis}>
              {basisLabel(basis)}
            </option>
          ))}
        </select>
      </label>
      <label className={s.check}>
        <input type="checkbox" checked={value.isSpecial} onChange={(e) => set({ isSpecial: e.target.checked })} />
        Special
      </label>
      {value.isSpecial && (
        <>
          <label className={c.field}>
            Condition
            <select
              value={value.condition}
              onChange={(e) => {
                const condition = e.target.value as "" | ConditionKind;
                set(condition === "MultiBuy" ? { condition, basis: "Package" } : { condition });
              }}
            >
              <option value="">None</option>
              <option value="MultiBuy">MultiBuy</option>
              <option value="Member">Member</option>
            </select>
          </label>
          {multiBuy && (
            <label className={c.field}>
              Quantity to buy
              <input
                type="number"
                inputMode="numeric"
                value={value.quantity}
                onChange={(e) => set({ quantity: e.target.value })}
                placeholder="The price on the tag is for this many"
              />
            </label>
          )}
          {value.condition && (
            <label className={c.field}>
              Condition wording
              <input
                value={value.conditionText}
                onChange={(e) => set({ conditionText: e.target.value })}
                placeholder={value.condition === "Member" ? "Member price" : `Leave blank for “2 for ${currency}5”`}
                maxLength={60}
              />
            </label>
          )}
          <label className={c.field}>
            Regular price on the tag (optional)
            <input
              type="number"
              inputMode="decimal"
              min="0"
              step="0.01"
              value={value.claimedRegularPrice}
              onChange={(e) => set({ claimedRegularPrice: e.target.value })}
              placeholder={`${currency} ${multiBuy ? "per package" : `per ${basisLabel(value.basis)}`}`}
            />
          </label>
        </>
      )}
    </div>
  );
}
