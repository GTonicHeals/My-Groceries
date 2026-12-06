import { useState, type FormEvent } from "react";
import { useProducts } from "../../api/catalog";
import { errorText } from "../../api/client";
import { useCutOffs } from "../../api/cutOffs";
import { useCurrencySymbol } from "../../api/settings";
import { useRecordSighting } from "../../api/sightings";
import { useStores } from "../../api/stores";
import type { Item, Product } from "../../api/types";
import { ConfirmDialog } from "../../ui/ConfirmDialog";
import c from "../catalog/catalog.module.css";
import { VerdictNote } from "../verdict/VerdictNote";
import { deriveUnitPrice } from "../verdict/unitPrice";
import { isImplausible } from "../verdict/verdict";
import { StorePicker } from "./StorePicker";
import { formatMoney, formatUnitPrice, todayLocal } from "./format";
import s from "./sightings.module.css";

interface Chosen {
  item: Item;
  product: Product;
}

/**
 * Record a price at the shelf: find the Item, choose the Store, enter the package price and whether it is a
 * Special, and save. Each Sighting gets its id here; a failed save is retried under the same id, so the server
 * never keeps two.
 */
export function RecordPage() {
  const currency = useCurrencySymbol();
  const stores = useStores();
  const record = useRecordSighting();
  const [search, setSearch] = useState("");
  const products = useProducts(search);
  const [chosen, setChosen] = useState<Chosen | null>(null);
  const [storeId, setStoreId] = useState("");
  const [date, setDate] = useState(todayLocal);
  const [price, setPrice] = useState("");
  const [isSpecial, setIsSpecial] = useState(false);
  const [id, setId] = useState(() => crypto.randomUUID());
  const [problem, setProblem] = useState<string | null>(null);
  const [saved, setSaved] = useState<string | null>(null);
  const [confirming, setConfirming] = useState(false);
  const cutOffs = useCutOffs(chosen?.product.id).data;

  const searching = search.trim().length > 0;
  const choices = searching ? (products.data ?? []).flatMap((product) => product.items.map((item) => ({ item, product }))) : [];

  // The Verdict is for the price being entered, against saved history only.
  const enteredPrice = Number(price);
  const unitPrice = chosen && price.trim() && enteredPrice > 0 ? deriveUnitPrice(enteredPrice, chosen.item.packageSize) : null;

  const onSave = (e: FormEvent) => {
    e.preventDefault();
    setSaved(null);
    if (!chosen) return setProblem("Find and choose an Item.");
    if (!storeId) return setProblem("Choose a Store.");
    if (!date) return setProblem("Choose a date.");
    if (!price.trim() || !(enteredPrice > 0)) return setProblem("Enter a price above zero.");
    setProblem(null);
    if (unitPrice !== null && cutOffs && isImplausible(unitPrice, cutOffs)) return setConfirming(true);
    save(chosen);
  };

  const save = (item: Chosen) => {
    record.mutate(
      { id, itemId: item.item.id, storeId: Number(storeId), date, price: enteredPrice, isSpecial },
      {
        onSuccess: (sighting) => {
          const store = stores.data?.find((x) => x.id === sighting.storeId)?.name ?? sighting.storeName;
          const unit =
            sighting.unitPrice === null ? "" : ` (${formatUnitPrice(currency, sighting.unitPrice, item.product.measure)})`;
          setSaved(`Saved ${sighting.itemName} at ${store}: ${formatMoney(currency, sighting.price)}${unit}`);
          // Ready for the next price at the same Store; a new Sighting needs a new id.
          setChosen(null);
          setSearch("");
          setPrice("");
          setIsSpecial(false);
          setId(crypto.randomUUID());
        },
      },
    );
  };

  return (
    <section>
      <h1 className={c.title}>Record a price</h1>
      <form className={c.card} aria-label="Record a price" onSubmit={onSave}>
        {chosen ? (
          <div className={s.chosen}>
            <span>
              <strong>{chosen.item.name}</strong> <span className={c.hint}>({chosen.product.name})</span>
            </span>
            <button type="button" className={c.secondary} onClick={() => setChosen(null)}>
              Change Item
            </button>
          </div>
        ) : (
          <>
            <label className={c.field}>
              Find an Item
              <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name or brand" />
            </label>
            {searching && choices.length === 0 && !products.isFetching && <p className={c.hint}>No Item matches.</p>}
            {choices.length > 0 && (
              <ul className={s.results}>
                {choices.map(({ item, product }) => (
                  <li key={item.id}>
                    <button type="button" className={s.pick} onClick={() => setChosen({ item, product })}>
                      {item.name}
                      <span className={c.meta}>{product.name}</span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </>
        )}

        <StorePicker value={storeId} onChange={setStoreId} />

        <div className={s.fields}>
          <label className={c.field}>
            Date
            <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
          </label>
          <label className={c.field}>
            Price on the tag
            <input
              type="number"
              inputMode="decimal"
              min="0"
              step="0.01"
              value={price}
              onChange={(e) => setPrice(e.target.value)}
              placeholder={`${currency} for the package, before tax`}
            />
          </label>
          <label className={s.check}>
            <input type="checkbox" checked={isSpecial} onChange={(e) => setIsSpecial(e.target.checked)} />
            Special
          </label>
        </div>

        {chosen && unitPrice !== null && cutOffs && (
          <VerdictNote unitPrice={unitPrice} cutOffs={cutOffs} measure={chosen.product.measure} currency={currency} />
        )}

        {problem && <p role="alert" className={c.error}>{problem}</p>}
        {record.isError && <p role="alert" className={c.error}>{errorText(record.error)}</p>}
        {saved && <p role="status" className={s.saved}>{saved}</p>}
        <div className={c.actions}>
          <button type="submit" className={c.primary} disabled={record.isPending}>
            Save
          </button>
        </div>
      </form>
      <ConfirmDialog
        open={confirming}
        title="Are you sure?"
        message={
          unitPrice !== null && chosen
            ? `${formatUnitPrice(currency, unitPrice, chosen.product.measure)} is far from the usual price for ${chosen.product.name}. Check the tag before saving.`
            : ""
        }
        confirmLabel="Save anyway"
        busy={record.isPending}
        onConfirm={() => {
          setConfirming(false);
          if (chosen) save(chosen);
        }}
        onCancel={() => setConfirming(false)}
      />
    </section>
  );
}
