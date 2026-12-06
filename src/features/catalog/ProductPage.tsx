import { useState, type FormEvent } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";
import {
  useAddItem,
  useDeleteItem,
  useDeleteProduct,
  useProduct,
  useRenameProduct,
  useUpdateItem,
} from "../../api/catalog";
import { ApiError, errorText, isAuthRedirect } from "../../api/client";
import type { Item, Product } from "../../api/types";
import { ConfirmDialog } from "../../ui/ConfirmDialog";
import { SightingHistory } from "../sightings/SightingHistory";
import { ItemForm } from "./ItemForm";
import { MoveItem } from "./MoveItem";
import s from "./catalog.module.css";
import { baseUnit, formatSize } from "./units";

/** One Product: rename it, manage its Items, or delete it. */
export function ProductPage() {
  const id = Number(useParams().id);
  const product = useProduct(id);

  if (product.error instanceof ApiError && product.error.status === 404) {
    return (
      <section>
        <p>This Product was not found.</p>
        <Link to="/products">Back to Products</Link>
      </section>
    );
  }
  if (product.isError) {
    return isAuthRedirect(product.error) ? null : (
      <p role="alert" className={s.error}>We couldn't load this Product. Please try again.</p>
    );
  }
  if (!product.data) return null;
  return <ProductDetail key={product.data.id} product={product.data} />;
}

function ProductDetail({ product }: { product: Product }) {
  const navigate = useNavigate();
  const rename = useRenameProduct(product.id);
  const deleteProduct = useDeleteProduct(product.id);
  const addItem = useAddItem(product.id);
  const updateItem = useUpdateItem();
  const deleteItem = useDeleteItem();
  const [name, setName] = useState(product.name);
  // `?edit=<item id>` opens that Item's form, as the link from the phone's "add its conversion" hint does.
  const [params] = useSearchParams();
  const [editingId, setEditingId] = useState<number | null>(() => Number(params.get("edit")) || null);
  const [movingId, setMovingId] = useState<number | null>(null);
  const [moved, setMoved] = useState<string | null>(null);
  const [confirming, setConfirming] = useState<{ kind: "product" } | { kind: "item"; item: Item } | null>(null);
  // A refused delete (the server explains why) or a failed one.
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const onRename = (e: FormEvent) => {
    e.preventDefault();
    rename.mutate(name, { onSuccess: (p) => setName(p.name) });
  };

  const onConfirmDelete = () => {
    if (!confirming) return;
    setDeleteError(null);
    const done = {
      onSuccess: () => {
        setConfirming(null);
        if (confirming.kind === "product") navigate("/products");
      },
      onError: (e: unknown) => {
        setConfirming(null);
        setDeleteError(errorText(e));
      },
    };
    if (confirming.kind === "product") deleteProduct.mutate(undefined, done);
    else deleteItem.mutate(confirming.item.id, done);
  };

  return (
    <section>
      <Link to="/products" className={s.back}>
        Products
      </Link>
      <h1 className={s.title}>{product.name}</h1>
      <p className={s.hint}>
        Counted by {product.measure} (sizes in {baseUnit(product.measure)})
      </p>

      <form className={s.card} aria-label="Rename product" onSubmit={onRename}>
        <label className={s.field}>
          Product name
          <input value={name} onChange={(e) => setName(e.target.value)} />
        </label>
        {rename.isError && <p role="alert" className={s.error}>{errorText(rename.error)}</p>}
        <div className={s.actions}>
          <button type="submit" className={s.secondary} disabled={rename.isPending}>
            Rename
          </button>
        </div>
      </form>

      <h2 className={s.sectionTitle}>Items</h2>
      {deleteError && <p role="alert" className={s.error}>{deleteError}</p>}
      {moved && <p role="status" className={s.hint}>{moved}</p>}
      {product.items.length === 0 ? (
        <p className={s.hint}>No Items yet. Add the brands and sizes you buy.</p>
      ) : (
        <ul className={s.list}>
          {product.items.map((item) =>
            editingId === item.id ? (
              <li key={item.id} className={s.row}>
                <ItemForm
                  measure={product.measure}
                  item={item}
                  onSave={(input) => updateItem.mutateAsync({ id: item.id, item: input }).then(() => setEditingId(null))}
                  onCancel={() => setEditingId(null)}
                />
              </li>
            ) : movingId === item.id ? (
              <li key={item.id} className={s.row}>
                <MoveItem
                  item={item}
                  from={product}
                  onDone={(to) => {
                    setMovingId(null);
                    setMoved(`Moved ${item.name} to ${to.name}.`);
                  }}
                  onCancel={() => setMovingId(null)}
                />
              </li>
            ) : (
              <li key={item.id} className={s.row}>
                <div>
                  <span className={s.rowName}>{item.name}</span>
                  <span className={s.meta}>
                    {item.brand ? `${item.brand} · ` : ""}
                    <span>{formatSize(item.packageSize, item.soldAs)}</span>
                    {item.soldAs !== product.measure && (
                      <span>
                        {item.conversion === null
                          ? " · needs a conversion"
                          : ` · 1 ${baseUnit(item.soldAs)} ≈ ${formatSize(item.conversion, product.measure)}`}
                      </span>
                    )}
                  </span>
                </div>
                <div className={s.actions}>
                  <button type="button" className={s.secondary} aria-label={`Edit ${item.name}`} onClick={() => setEditingId(item.id)}>
                    Edit
                  </button>
                  <button type="button" className={s.secondary} aria-label={`Move ${item.name}`} onClick={() => setMovingId(item.id)}>
                    Move
                  </button>
                  <button
                    type="button"
                    className={s.danger}
                    aria-label={`Delete ${item.name}`}
                    onClick={() => setConfirming({ kind: "item", item })}
                  >
                    Delete
                  </button>
                </div>
              </li>
            ),
          )}
        </ul>
      )}

      <div className={s.card}>
        <h3 className={s.cardTitle}>Add an Item</h3>
        <ItemForm measure={product.measure} onSave={(input) => addItem.mutateAsync(input)} />
      </div>

      <SightingHistory product={product} />

      <div className={s.actions}>
        <button type="button" className={s.danger} onClick={() => setConfirming({ kind: "product" })}>
          Delete product
        </button>
      </div>

      <ConfirmDialog
        open={confirming !== null}
        title={confirming?.kind === "item" ? `Delete ${confirming.item.name}?` : `Delete ${product.name}?`}
        message={
          confirming?.kind === "item"
            ? "This cannot be undone."
            : `This cannot be undone.${product.items.length > 0 ? ` Its ${product.items.length} Items are deleted with it.` : ""}`
        }
        confirmLabel="Delete"
        busy={deleteProduct.isPending || deleteItem.isPending}
        onConfirm={onConfirmDelete}
        onCancel={() => setConfirming(null)}
      />
    </section>
  );
}
