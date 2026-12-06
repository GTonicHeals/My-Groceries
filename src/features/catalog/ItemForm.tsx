import { useState, type FormEvent } from "react";
import { errorText } from "../../api/client";
import type { Item, ItemInput, Measure } from "../../api/types";
import s from "./catalog.module.css";
import { baseUnit, entryUnits, splitSize, toBaseUnits } from "./units";

interface ItemFormProps {
  /** The Product's Measure: what an Item is sold by unless told otherwise. */
  measure: Measure;
  /** The Item being edited; omit to add a new one. */
  item?: Item;
  /**
   * Starting values for a new Item (a scanned barcode, a lookup's suggestions), read once when the form mounts.
   * `packageSize` is in the base unit of `soldAs`. Ignored when editing.
   */
  initial?: Partial<Pick<ItemInput, "name" | "brand" | "barcode" | "soldAs" | "packageSize">>;
  /** Saves the Item (size and conversion in base units). Rejects with an ApiError the form shows. */
  onSave(input: ItemInput): Promise<unknown>;
  onCancel?(): void;
}

const MEASURES: Measure[] = ["Weight", "Volume", "Count"];

/**
 * Add or edit an Item. The size is typed in a natural unit of the Measure the Item is sold by, and an Item sold
 * differently from its Product also takes a conversion ("1 each ≈ 120 g"); both go to `onSave` in base units.
 * A value left as it was opened is sent back exactly as stored, never re-rounded through the form.
 */
export function ItemForm({ measure, item, initial, onSave, onCancel }: ItemFormProps) {
  const [name, setName] = useState(item?.name ?? initial?.name ?? "");
  const [brand, setBrand] = useState(item?.brand ?? initial?.brand ?? "");
  const [barcode, setBarcode] = useState(item?.barcode ?? initial?.barcode ?? "");
  const [soldAs, setSoldAs] = useState<Measure>(item?.soldAs ?? initial?.soldAs ?? measure);
  // The stored values as the form shows them (to six places, so reopening alters nothing).
  const initialSize = item
    ? splitSize(item.packageSize, item.soldAs, 6)
    : initial?.packageSize
      ? splitSize(initial.packageSize, soldAs, 6)
      : { amount: "", unit: entryUnits(soldAs)[0] };
  const initialConversion =
    item?.conversion != null ? splitSize(item.conversion, measure, 6) : { amount: "", unit: entryUnits(measure)[0] };
  const [amount, setAmount] = useState(initialSize.amount);
  const [unit, setUnit] = useState(initialSize.unit);
  const [conversion, setConversion] = useState(initialConversion.amount);
  const [conversionUnit, setConversionUnit] = useState(initialConversion.unit);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const soldDifferently = soldAs !== measure;

  // A conversion says how much of the Product one sold-as unit is: it means nothing for another Measure.
  const changeSoldAs = (next: Measure) => {
    setSoldAs(next);
    setUnit(entryUnits(next)[0]);
    setConversion("");
    setConversionUnit(entryUnits(measure)[0]);
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    const size = Number(amount);
    if (!amount.trim() || !(size > 0)) {
      setError("Package size must be more than zero.");
      return;
    }
    const factor = Number(conversion);
    if (soldDifferently && conversion.trim() && !(factor > 0)) {
      setError("A conversion must be more than zero.");
      return;
    }
    setError(null);
    setSaving(true);
    try {
      const sizeUntouched = soldAs === item?.soldAs && amount === initialSize.amount && unit === initialSize.unit;
      const conversionUntouched = conversion === initialConversion.amount && conversionUnit === initialConversion.unit;
      await onSave({
        name,
        brand: brand.trim() || null,
        barcode: barcode.trim() || null,
        soldAs,
        packageSize: sizeUntouched && item ? item.packageSize : toBaseUnits(size, unit, soldAs),
        conversion:
          !soldDifferently || !conversion.trim()
            ? null
            : conversionUntouched && item
              ? item.conversion
              : toBaseUnits(factor, conversionUnit, measure),
      });
      if (!item) {
        setName("");
        setBrand("");
        setBarcode("");
        setAmount("");
        setConversion("");
      }
    } catch (err) {
      setError(errorText(err));
    } finally {
      setSaving(false);
    }
  };

  return (
    <form className={s.itemForm} aria-label={item ? "Edit item" : "New item"} onSubmit={submit}>
      <label className={s.field}>
        Item name
        <input value={name} onChange={(e) => setName(e.target.value)} />
      </label>
      <label className={s.field}>
        Brand (optional)
        <input value={brand} onChange={(e) => setBrand(e.target.value)} />
      </label>
      <label className={s.field}>
        Barcode (optional)
        <input inputMode="numeric" value={barcode} onChange={(e) => setBarcode(e.target.value)} />
      </label>
      <label className={s.field}>
        Sold by
        <select value={soldAs} onChange={(e) => changeSoldAs(e.target.value as Measure)}>
          {MEASURES.map((m) => (
            <option key={m} value={m}>
              {m}
            </option>
          ))}
        </select>
      </label>
      <div className={s.sizeRow}>
        <label className={s.field}>
          Package size
          <input type="number" inputMode="decimal" step="any" min="0" value={amount} onChange={(e) => setAmount(e.target.value)} />
        </label>
        <label className={s.field}>
          Unit
          <select value={unit} onChange={(e) => setUnit(e.target.value)}>
            {entryUnits(soldAs).map((u) => (
              <option key={u}>{u}</option>
            ))}
          </select>
        </label>
      </div>
      {soldDifferently && (
        <>
          <p className={s.hint}>
            This Product is counted by {measure}. Say how much of it 1 {baseUnit(soldAs)} is, so prices compare (for example,
            1 each ≈ 120 g).
          </p>
          <div className={s.sizeRow}>
            <label className={s.field}>
              1 {baseUnit(soldAs)} ≈
              <input
                type="number"
                inputMode="decimal"
                step="any"
                min="0"
                value={conversion}
                onChange={(e) => setConversion(e.target.value)}
              />
            </label>
            <label className={s.field}>
              Conversion unit
              <select value={conversionUnit} onChange={(e) => setConversionUnit(e.target.value)}>
                {entryUnits(measure).map((u) => (
                  <option key={u}>{u}</option>
                ))}
              </select>
            </label>
          </div>
        </>
      )}
      {error && <p role="alert" className={s.error}>{error}</p>}
      <div className={s.actions}>
        <button type="submit" className={s.primary} disabled={saving}>
          {item ? "Save" : "Add item"}
        </button>
        {onCancel && (
          <button type="button" className={s.secondary} onClick={onCancel}>
            Cancel
          </button>
        )}
      </div>
    </form>
  );
}
