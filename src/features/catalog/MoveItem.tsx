import { useState } from "react";
import { useMoveItem, useProducts } from "../../api/catalog";
import { errorText } from "../../api/client";
import type { Item, Product } from "../../api/types";
import { ConfirmDialog } from "../../ui/ConfirmDialog";
import s from "./catalog.module.css";

/** What a move to `target` costs the Item: a conversion expressed in the old Product's unit, and so its Unit price. */
export function moveWarning(item: Item, from: Product, target: Product): string | null {
  if (target.measure === from.measure) return null;
  const parts: string[] = [];
  if (item.conversion !== null) parts.push(`Its conversion is counted in ${from.measure}, so it is cleared.`);
  if (item.soldAs !== target.measure) {
    parts.push(
      `${target.name} is counted by ${target.measure}, so this Item has no Unit price until you add a conversion. Its Sightings are left out of the cut-offs until then.`,
    );
  }
  return parts.length > 0 ? parts.join(" ") : null;
}

/** Finds the Product to move an Item to by search, warns when the move costs the Item its conversion or Unit price. */
export function MoveItem({ item, from, onDone, onCancel }: { item: Item; from: Product; onDone(to: Product): void; onCancel(): void }) {
  const [search, setSearch] = useState("");
  const [target, setTarget] = useState<Product | null>(null);
  const products = useProducts(search);
  const move = useMoveItem();

  const run = (to: Product) => move.mutate({ id: item.id, productId: to.id }, { onSuccess: () => onDone(to) });
  const choose = (to: Product) => {
    if (moveWarning(item, from, to)) setTarget(to);
    else run(to);
  };
  const others = (products.data ?? []).filter((p) => p.id !== from.id);

  return (
    <div className={s.itemForm}>
      <label className={s.field}>
        Move to Product
        <input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Search Products" />
      </label>
      <ul className={s.list} aria-label="Products to move to">
        {others.map((p) => (
          <li key={p.id} className={s.row}>
            <span>
              <span className={s.rowName}>{p.name}</span>
              <span className={s.meta}>{p.measure}</span>
            </span>
            <button type="button" className={s.secondary} aria-label={`Move to ${p.name}`} disabled={move.isPending} onClick={() => choose(p)}>
              Move here
            </button>
          </li>
        ))}
      </ul>
      {move.isError && <p role="alert" className={s.error}>{errorText(move.error)}</p>}
      <div className={s.actions}>
        <button type="button" className={s.secondary} onClick={onCancel}>
          Cancel
        </button>
      </div>
      <ConfirmDialog
        open={target !== null}
        title={target ? `Move ${item.name} to ${target.name}?` : ""}
        message={target ? (moveWarning(item, from, target) ?? "") : ""}
        confirmLabel="Move"
        busy={move.isPending}
        onConfirm={() => target && run(target)}
        onCancel={() => setTarget(null)}
      />
    </div>
  );
}
