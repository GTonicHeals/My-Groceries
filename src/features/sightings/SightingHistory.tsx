import { useState, type FormEvent } from "react";
import { Link } from "react-router";
import { errorText, isAuthRedirect } from "../../api/client";
import { useCurrencySymbol } from "../../api/settings";
import { useDeleteSighting, useProductSightings, useUpdateSighting } from "../../api/sightings";
import type { Product, Sighting } from "../../api/types";
import { ConfirmDialog } from "../../ui/ConfirmDialog";
import c from "../catalog/catalog.module.css";
import { StorePicker } from "./StorePicker";
import { formatMoney, formatUnitPrice } from "./format";
import s from "./sightings.module.css";

/** A Product's Sightings, newest first, each with its Unit price; they can be edited and deleted here. */
export function SightingHistory({ product }: { product: Product }) {
  const sightings = useProductSightings(product.id);
  const currency = useCurrencySymbol();
  const remove = useDeleteSighting();
  const [editingId, setEditingId] = useState<string | null>(null);
  const [deleting, setDeleting] = useState<Sighting | null>(null);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const onConfirmDelete = () => {
    if (!deleting) return;
    setDeleteError(null);
    remove.mutate(deleting.id, {
      onSuccess: () => setDeleting(null),
      onError: (e) => {
        setDeleting(null);
        setDeleteError(errorText(e));
      },
    });
  };

  return (
    <>
      <h2 className={c.sectionTitle}>Price history</h2>
      {sightings.isError ? (
        isAuthRedirect(sightings.error) ? null : (
          <p role="alert" className={c.error}>We couldn't load the price history. Please try again.</p>
        )
      ) : !sightings.data ? null : (
        <>
          {deleteError && <p role="alert" className={c.error}>{deleteError}</p>}
          {sightings.data.length === 0 ? (
            <p className={c.hint}>
              No prices recorded yet. <Link to="/record">Record a price</Link>
            </p>
          ) : (
            <ul className={c.list} aria-label="Price history">
              {sightings.data.map((sighting) =>
                editingId === sighting.id ? (
                  <li key={sighting.id} className={c.row}>
                    <EditSighting product={product} sighting={sighting} onDone={() => setEditingId(null)} />
                  </li>
                ) : (
                  <li key={sighting.id} className={c.row}>
                    <div>
                      <span className={c.rowName}>
                        {sighting.itemName}
                        {sighting.isSpecial && <span className={s.special}>Special</span>}
                      </span>
                      <span className={c.meta}>
                        {sighting.storeName} · {sighting.date}
                      </span>
                      <span className={c.meta}>
                        {formatMoney(currency, sighting.price)}
                        {sighting.unitPrice !== null && (
                          <>
                            {" · "}
                            <span className={s.unitPrice}>{formatUnitPrice(currency, sighting.unitPrice, product.measure)}</span>
                          </>
                        )}
                      </span>
                    </div>
                    <div className={c.actions}>
                      <button type="button" className={c.secondary} onClick={() => setEditingId(sighting.id)}>
                        Edit
                      </button>
                      <button type="button" className={c.danger} onClick={() => setDeleting(sighting)}>
                        Delete
                      </button>
                    </div>
                  </li>
                ),
              )}
            </ul>
          )}
        </>
      )}
      <ConfirmDialog
        open={deleting !== null}
        title="Delete this price?"
        message={deleting ? `${deleting.itemName} at ${deleting.storeName} on ${deleting.date}. This cannot be undone.` : ""}
        confirmLabel="Delete"
        busy={remove.isPending}
        onConfirm={onConfirmDelete}
        onCancel={() => setDeleting(null)}
      />
    </>
  );
}

function EditSighting({ product, sighting, onDone }: { product: Product; sighting: Sighting; onDone(): void }) {
  const update = useUpdateSighting();
  const [itemId, setItemId] = useState(String(sighting.itemId));
  const [storeId, setStoreId] = useState(String(sighting.storeId));
  const [date, setDate] = useState(sighting.date);
  const [price, setPrice] = useState(String(sighting.price));
  const [isSpecial, setIsSpecial] = useState(sighting.isSpecial);
  const [problem, setProblem] = useState<string | null>(null);

  const onSave = (e: FormEvent) => {
    e.preventDefault();
    const amount = Number(price);
    if (!storeId) return setProblem("Choose a Store.");
    if (!date) return setProblem("Choose a date.");
    if (!price.trim() || !(amount > 0)) return setProblem("Enter a price above zero.");
    setProblem(null);
    update.mutate(
      { id: sighting.id, input: { itemId: Number(itemId), storeId: Number(storeId), date, price: amount, isSpecial } },
      { onSuccess: onDone },
    );
  };

  return (
    <form className={s.fields} aria-label="Edit price" onSubmit={onSave}>
      <label className={c.field}>
        Item
        <select value={itemId} onChange={(e) => setItemId(e.target.value)}>
          {product.items.map((item) => (
            <option key={item.id} value={item.id}>
              {item.name}
            </option>
          ))}
        </select>
      </label>
      <StorePicker value={storeId} onChange={setStoreId} />
      <label className={c.field}>
        Date
        <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
      </label>
      <label className={c.field}>
        Price on the tag
        <input type="number" inputMode="decimal" min="0" step="0.01" value={price} onChange={(e) => setPrice(e.target.value)} />
      </label>
      <label className={s.check}>
        <input type="checkbox" checked={isSpecial} onChange={(e) => setIsSpecial(e.target.checked)} />
        Special
      </label>
      {problem && <p role="alert" className={c.error}>{problem}</p>}
      {update.isError && <p role="alert" className={c.error}>{errorText(update.error)}</p>}
      <div className={c.actions}>
        <button type="submit" className={c.primary} disabled={update.isPending}>
          Save
        </button>
        <button type="button" className={c.secondary} onClick={onDone}>
          Cancel
        </button>
      </div>
    </form>
  );
}
