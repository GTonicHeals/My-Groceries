import { useState, type FormEvent } from "react";
import { useProduct, useProducts } from "../../api/catalog";
import { errorText, isServerUnreachable } from "../../api/client";
import { useCutOffs } from "../../api/cutOffs";
import { usePriceDisplay } from "../pricing/usePriceDisplay";
import { useRecordSighting } from "../../api/sightings";
import { useStores } from "../../api/stores";
import type { Item, Product } from "../../api/types";
import { ConfirmDialog } from "../../ui/ConfirmDialog";
import c from "../catalog/catalog.module.css";
import { Link, useSearchParams } from "react-router";
import { VerdictNote } from "../verdict/VerdictNote";
import { deriveUnitPrice, needsConversion } from "../verdict/unitPrice";
import { isImplausible } from "../verdict/verdict";
import v from "../verdict/verdict.module.css";
import { StorePicker } from "./StorePicker";
import { TagFieldsForm } from "./TagFieldsForm";
import { todayLocal } from "./format";
import s from "./sightings.module.css";
import { basisFitting, conditionWording, effectivePriceOf, emptyTag, parseTag, unitPriceOf } from "./tagFields";

// Only when the phone has no account to keep the price for (it was never opened online): otherwise it waits to send.
const NOT_SAVED_OFFLINE =
  "The server can't be reached, so this price isn't saved yet. What you entered is still here: save again once you're back online.";

interface Chosen {
  item: Item;
  product: Product;
}

/**
 * Record a price at the shelf: find the Item, choose the Store, enter the tag as printed (per package or per
 * weight, with any Condition and regular price) and save. Each Sighting gets its id here; a failed save is retried under the same id, so the server
 * never keeps two. With no connection the Sighting waits on the phone under that id, to be sent later.
 */
export function RecordPage() {
  const price = usePriceDisplay();
  const stores = useStores();
  const record = useRecordSighting();
  const [search, setSearch] = useState("");
  const products = useProducts(search);
  // An Item can arrive chosen (`?product=&item=`, from a scan) until the user picks another or none.
  const [params] = useSearchParams();
  const presetProduct = useProduct(Number(params.get("product")), params.has("product") && params.has("item"));
  const presetItem = presetProduct.data?.items.find((i) => i.id === Number(params.get("item")));
  const [picked, setChosen] = useState<Chosen | null | undefined>(undefined);
  const chosen = picked !== undefined ? picked : presetItem ? { item: presetItem, product: presetProduct.data! } : null;
  const [storeId, setStoreId] = useState("");
  const [tag, setTag] = useState(() => emptyTag(todayLocal()));
  const [id, setId] = useState(() => crypto.randomUUID());
  const [problem, setProblem] = useState<string | null>(null);
  const [saved, setSaved] = useState<string | null>(null);
  const [confirming, setConfirming] = useState(false);
  const cutOffsQuery = useCutOffs(chosen?.product.id);
  const cutOffs = cutOffsQuery.data;

  const searching = search.trim().length > 0;
  const choices = searching ? (products.data ?? []).flatMap((product) => product.items.map((item) => ({ item, product }))) : [];

  // The Verdict is for the price being entered, against saved history only.
  const parsed = parseTag(tag);
  const unitPrice = chosen ? unitPriceOf(tag, chosen.item, chosen.product.measure) : null;
  // Only a tag that cannot be priced without the conversion is affected: a per-kg tag on an Item sold each is not.
  const missingConversion =
    chosen !== null &&
    needsConversion(chosen.item, chosen.product.measure) &&
    deriveUnitPrice({
      price: 1,
      packageSize: chosen.item.packageSize,
      productMeasure: chosen.product.measure,
      soldAs: chosen.item.soldAs,
      conversion: chosen.item.conversion,
      basis: parsed.ok ? parsed.input.basis : tag.basis,
    }) === null;
  const choose = (next: Chosen | null) => {
    setChosen(next);
    // A per-weight price only fits a Product counted in that weight or volume.
    setTag((t) => ({ ...t, basis: basisFitting(t.basis, next?.product.measure, next?.item.soldAs) }));
  };

  const onSave = (e: FormEvent) => {
    e.preventDefault();
    setSaved(null);
    if (!chosen) return setProblem("Find and choose an Item.");
    if (!storeId) return setProblem("Choose a Store.");
    if (!parsed.ok) return setProblem(parsed.problem);
    setProblem(null);
    if (unitPrice !== null && cutOffs && isImplausible(unitPrice, cutOffs)) return setConfirming(true);
    save(chosen);
  };

  const save = (item: Chosen) => {
    if (!parsed.ok) return;
    const storeName = stores.data?.find((x) => x.id === Number(storeId))?.name ?? "";
    record.mutate(
      { sighting: { id, itemId: item.item.id, storeId: Number(storeId), ...parsed.input }, itemName: item.item.name, storeName },
      {
        onSuccess: (sighting) => {
          if (sighting === null) {
            setSaved(`Waiting to send: ${item.item.name} at ${storeName}: ${price.tagPrice(parsed.input.price, parsed.input.basis)}`);
          } else {
            const store = stores.data?.find((x) => x.id === sighting.storeId)?.name ?? sighting.storeName;
            const unit =
              sighting.unitPrice === null ? "" : ` (${price.unitPrice(sighting.unitPrice, item.product.measure)})`;
            setSaved(`Saved ${sighting.itemName} at ${store}: ${price.tagPrice(sighting.price, sighting.basis)}${unit}`);
          }
          // Ready for the next price at the same Store; a new Sighting needs a new id.
          setChosen(null);
          setSearch("");
          setTag((t) => ({ ...emptyTag(t.date) }));
          setId(crypto.randomUUID());
        },
      },
    );
  };

  return (
    <section>
      <h1 className={c.title}>Record a price</h1>
      <p>
        <Link to="/scan">Scan a barcode</Link>
      </p>
      <form className={c.card} aria-label="Record a price" onSubmit={onSave}>
        {chosen ? (
          <div className={s.chosen}>
            <span>
              <strong>{chosen.item.name}</strong> <span className={c.hint}>({chosen.product.name})</span>
            </span>
            <button type="button" className={c.secondary} onClick={() => choose(null)}>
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
                    <button type="button" className={s.pick} onClick={() => choose({ item, product })}>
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

        <TagFieldsForm
          value={tag}
          onChange={setTag}
          measure={chosen?.product.measure}
          soldAs={chosen?.item.soldAs}
          currency={price.currencySymbol}
        />

        {chosen && missingConversion && (
          <p className={v.pending}>
            No Verdict: {chosen.item.name} is sold by {chosen.item.soldAs}, not {chosen.product.measure}, so it has no Unit price.{" "}
            <Link to={`/products/${chosen.product.id}?edit=${chosen.item.id}`}>Add its conversion</Link>
          </p>
        )}

        {chosen && !missingConversion && unitPrice !== null && parsed.ok && (
          cutOffs ? (
            <VerdictNote
              unitPrice={unitPrice}
              cutOffs={cutOffs}
              measure={chosen.product.measure}
              conditionText={parsed.input.condition ? conditionWording(tag, price.conditionAmount) : undefined}
              claimed={
                parsed.claimed === null ? undefined : { regularPrice: parsed.claimed, effectivePrice: effectivePriceOf(parsed) }
              }
            />
          ) : (
            // Saving stays allowed, but say that there is no Verdict (and so no "Are you sure?" check) yet.
            <p className={v.pending}>{cutOffsQuery.isError ? "Verdict unavailable" : "Checking history…"}</p>
          )
        )}

        {problem && <p role="alert" className={c.error}>{problem}</p>}
        {record.isError && (
          <p role="alert" className={c.error}>
            {isServerUnreachable(record.error) ? NOT_SAVED_OFFLINE : errorText(record.error)}
          </p>
        )}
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
            ? `${price.unitPrice(unitPrice, chosen.product.measure)} is far from the usual price for ${chosen.product.name}. Check the tag before saving.`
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
