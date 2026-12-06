import { useState, type FormEvent } from "react";
import { Link, useNavigate } from "react-router";
import { useCreateProduct, useProducts } from "../../api/catalog";
import { errorText, isAuthRedirect } from "../../api/client";
import type { Measure } from "../../api/types";
import s from "./catalog.module.css";
import { baseUnit, formatSize } from "./units";

const MEASURES: Measure[] = ["Weight", "Volume", "Count"];

/** Browse and search the account's Products, and create a new one. */
export function ProductsPage() {
  const [search, setSearch] = useState("");
  const products = useProducts(search);
  const create = useCreateProduct();
  const navigate = useNavigate();
  const [name, setName] = useState("");
  const [measure, setMeasure] = useState<Measure>("Weight");

  const onCreate = (e: FormEvent) => {
    e.preventDefault();
    create.mutate({ name, measure }, { onSuccess: (p) => navigate(`/products/${p.id}`) });
  };

  const searching = search.trim().length > 0;

  return (
    <section>
      <h1 className={s.title}>Products</h1>

      <form className={s.card} aria-label="New product" onSubmit={onCreate}>
        <h2 className={s.cardTitle}>New product</h2>
        <label className={s.field}>
          Name
          <input value={name} onChange={(e) => setName(e.target.value)} placeholder="2% milk" />
        </label>
        <label className={s.field}>
          Measure
          <select value={measure} onChange={(e) => setMeasure(e.target.value as Measure)}>
            {MEASURES.map((m) => (
              <option key={m} value={m}>
                {m} ({baseUnit(m)})
              </option>
            ))}
          </select>
        </label>
        <p className={s.hint}>The Measure cannot be changed later.</p>
        {create.isError && <p role="alert" className={s.error}>{errorText(create.error)}</p>}
        <div className={s.actions}>
          <button type="submit" className={s.primary} disabled={create.isPending}>
            Add product
          </button>
        </div>
      </form>

      <input
        type="search"
        className={s.search}
        aria-label="Search Products and Items"
        placeholder="Search Products and Items"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
      />

      {products.isError && !isAuthRedirect(products.error) ? (
        <p role="alert" className={s.error}>We couldn't load your Products. Please try again.</p>
      ) : products.data?.length === 0 ? (
        <p className={s.hint}>
          {searching ? `No Products or Items match “${search.trim()}”.` : "No Products yet. Add your first one above."}
        </p>
      ) : (
        <ul className={s.list}>
          {products.data?.map((p) => (
            <li key={p.id} className={s.row}>
              <Link to={`/products/${p.id}`} className={s.rowLink}>
                {p.name}
              </Link>
              <span className={s.meta}>{p.measure}</span>
              {p.items.length > 0 && (
                <ul className={s.itemSummary}>
                  {p.items.map((i) => (
                    <li key={i.id}>
                      {i.name} · {formatSize(i.packageSize, p.measure)}
                    </li>
                  ))}
                </ul>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
