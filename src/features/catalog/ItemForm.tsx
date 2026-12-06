import { useState, type FormEvent } from "react";
import { errorText } from "../../api/client";
import type { Item, ItemInput, Measure } from "../../api/types";
import s from "./catalog.module.css";
import { entryUnits, splitSize, toBaseUnits } from "./units";

interface ItemFormProps {
  measure: Measure;
  /** The Item being edited; omit to add a new one. */
  item?: Item;
  /** Saves the Item (size in base units). Rejects with an ApiError the form shows. */
  onSave(input: ItemInput): Promise<unknown>;
  onCancel?(): void;
}

/** Add or edit an Item. The size is typed in a natural unit and handed to `onSave` in the Product's base unit. */
export function ItemForm({ measure, item, onSave, onCancel }: ItemFormProps) {
  const units = entryUnits(measure);
  const initialSize = item ? splitSize(item.packageSize, measure) : { amount: "", unit: units[0] };
  const [name, setName] = useState(item?.name ?? "");
  const [brand, setBrand] = useState(item?.brand ?? "");
  const [amount, setAmount] = useState(initialSize.amount);
  const [unit, setUnit] = useState(initialSize.unit);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    const size = Number(amount);
    if (!amount.trim() || !(size > 0)) {
      setError("Package size must be more than zero.");
      return;
    }
    setError(null);
    setSaving(true);
    try {
      await onSave({ name, brand: brand.trim() || null, packageSize: toBaseUnits(size, unit, measure) });
      if (!item) {
        setName("");
        setBrand("");
        setAmount("");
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
      <div className={s.sizeRow}>
        <label className={s.field}>
          Package size
          <input type="number" inputMode="decimal" step="any" min="0" value={amount} onChange={(e) => setAmount(e.target.value)} />
        </label>
        <label className={s.field}>
          Unit
          <select value={unit} onChange={(e) => setUnit(e.target.value)}>
            {units.map((u) => (
              <option key={u}>{u}</option>
            ))}
          </select>
        </label>
      </div>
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
