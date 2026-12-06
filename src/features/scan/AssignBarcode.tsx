import { useState, type FormEvent } from "react";
import { useNavigate } from "react-router";
import { useAddItem, useCreateProduct, useProducts } from "../../api/catalog";
import { useBarcodeSuggestions } from "../../api/barcodeLookup";
import { errorText } from "../../api/client";
import type { ItemInput, Measure, Product } from "../../api/types";
import { ItemForm } from "../catalog/ItemForm";
import c from "../catalog/catalog.module.css";
import r from "../sightings/sightings.module.css";
import { recordPathFor } from "./recordPath";

const MEASURES: Measure[] = ["Weight", "Volume", "Count"];

/**
 * An unknown barcode, asked about once: put it on a new Item of an existing Product or of a new one. Saving the
 * Item goes straight to price entry for it, so every later scan of it goes to a Verdict.
 */
export function AssignBarcode({ barcode, onCancel }: { barcode: string; onCancel(): void }) {
  const [product, setProduct] = useState<Product | null>(null);
  // Start the lookup now, while a Product is being chosen; the new-Item form reads the same cached answer.
  useBarcodeSuggestions(barcode);

  return (
    <section>
      <h1 className={c.title}>New barcode</h1>
      <p>
        Barcode <strong>{barcode}</strong> is not on any Item yet.
      </p>
      {product ? (
        <NewItem product={product} barcode={barcode} onBack={() => setProduct(null)} />
      ) : (
        <ChooseProduct onChoose={setProduct} onCancel={onCancel} />
      )}
    </section>
  );
}

function ChooseProduct({ onChoose, onCancel }: { onChoose(p: Product): void; onCancel(): void }) {
  const [search, setSearch] = useState("");
  const products = useProducts(search);

  return (
    <div className={c.card}>
      <label className={c.field}>
        Find a Product
        <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name or brand" />
      </label>
      {products.data && products.data.length === 0 && <p className={c.hint}>No Product matches.</p>}
      {products.data && products.data.length > 0 && (
        <ul className={r.results}>
          {products.data.map((p) => (
            <li key={p.id}>
              <button type="button" className={r.pick} onClick={() => onChoose(p)}>
                {p.name}
              </button>
            </li>
          ))}
        </ul>
      )}
      <NewProduct initialName={search} onCreated={onChoose} />
      <div className={c.actions}>
        <button type="button" className={c.secondary} onClick={onCancel}>
          Cancel
        </button>
      </div>
    </div>
  );
}

function NewProduct({ initialName, onCreated }: { initialName: string; onCreated(p: Product): void }) {
  const create = useCreateProduct();
  const [open, setOpen] = useState(false);
  const [name, setName] = useState("");
  const [measure, setMeasure] = useState<Measure>("Weight");

  const submit = (e: FormEvent) => {
    e.preventDefault();
    create.mutate({ name, measure }, { onSuccess: onCreated });
  };

  if (!open)
    return (
      <button
        type="button"
        className={c.secondary}
        onClick={() => {
          setName(initialName.trim());
          setOpen(true);
        }}
      >
        New Product
      </button>
    );
  return (
    <form aria-label="New Product" onSubmit={submit} className={c.itemForm}>
      <label className={c.field}>
        Product name
        <input value={name} onChange={(e) => setName(e.target.value)} />
      </label>
      <label className={c.field}>
        Counted by
        <select value={measure} onChange={(e) => setMeasure(e.target.value as Measure)}>
          {MEASURES.map((m) => (
            <option key={m}>{m}</option>
          ))}
        </select>
      </label>
      {create.isError && <p role="alert" className={c.error}>{errorText(create.error)}</p>}
      <div className={c.actions}>
        <button type="submit" className={c.primary} disabled={create.isPending}>
          Create Product
        </button>
      </div>
    </form>
  );
}

function NewItem({ product, barcode, onBack }: { product: Product; barcode: string; onBack(): void }) {
  const navigate = useNavigate();
  const addItem = useAddItem(product.id);
  // The form reads its starting values only when it mounts, so it waits for the lookup (which can be skipped).
  const lookup = useBarcodeSuggestions(barcode);
  const [skipped, setSkipped] = useState(false);
  const save = async (input: ItemInput) => {
    const item = await addItem.mutateAsync(input);
    navigate(recordPathFor(product.id, item.id));
  };

  const waiting = lookup.isPending && !skipped;
  const suggestion = skipped ? null : (lookup.data ?? null);
  // A size is prefilled only when it is in the Product's own Measure; anything else stays a hint to read.
  const sizeFits = suggestion?.size != null && suggestion.measure === product.measure;

  return (
    <div className={c.card}>
      <h2 className={c.cardTitle}>New Item for {product.name}</h2>
      {waiting ? (
        <div role="status" className={c.actions}>
          <span>Looking up…</span>
          <button type="button" className={c.secondary} onClick={() => setSkipped(true)}>
            Type it myself
          </button>
        </div>
      ) : (
        <>
          {suggestion && (
            <p className={c.hint}>
              Suggested from Open Food Facts; check it against the package.
              {suggestion.quantity && !sizeFits && ` Open Food Facts lists the quantity as ${suggestion.quantity}.`}
            </p>
          )}
          <ItemForm
            measure={product.measure}
            initial={{
              barcode,
              name: suggestion?.name ?? undefined,
              brand: suggestion?.brand ?? undefined,
              ...(sizeFits ? { soldAs: product.measure, packageSize: suggestion.size! } : {}),
            }}
            onSave={save}
            onCancel={onBack}
          />
        </>
      )}
    </div>
  );
}
