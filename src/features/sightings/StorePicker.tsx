import { useState, type KeyboardEvent } from "react";
import { useAddStore, useStores } from "../../api/stores";
import { errorText } from "../../api/client";
import { StoreFromGps } from "../location/StoreFromGps";
import c from "../catalog/catalog.module.css";
import s from "./sightings.module.css";

interface StorePickerProps {
  /** The chosen Store's id, or "" for none. */
  value: string;
  onChange(id: string): void;
}

/** Choose the Store from the account's list (preselected from GPS when possible), or add one by name (which also chooses it). */
export function StorePicker({ value, onChange }: StorePickerProps) {
  const stores = useStores();
  const addStore = useAddStore();
  const [name, setName] = useState("");

  const add = () => {
    if (!name.trim()) return;
    addStore.mutate(name, {
      onSuccess: (store) => {
        setName("");
        onChange(String(store.id));
      },
    });
  };
  const onNameKey = (e: KeyboardEvent) => {
    if (e.key !== "Enter") return;
    e.preventDefault(); // Enter adds the Store, it does not save the price
    add();
  };

  return (
    <div className={s.storePicker}>
      <label className={c.field}>
        Store
        <select value={value} onChange={(e) => onChange(e.target.value)}>
          <option value="">Choose a Store</option>
          {stores.data?.map((store) => (
            <option key={store.id} value={store.id}>
              {store.name}
            </option>
          ))}
        </select>
      </label>
      <StoreFromGps stores={stores.data} value={value} onChange={onChange} />
      <div className={s.addStore}>
        <input
          aria-label="New Store name"
          placeholder="Not listed? Name a new Store"
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={onNameKey}
        />
        <button type="button" className={c.secondary} disabled={addStore.isPending || !name.trim()} onClick={add}>
          Add Store
        </button>
      </div>
      {addStore.isError && <p role="alert" className={c.error}>{errorText(addStore.error)}</p>}
    </div>
  );
}
