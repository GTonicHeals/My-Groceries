import { useState, type FormEvent } from "react";
import { Link } from "react-router";
import {
  useAddChain,
  useChains,
  useDeleteChain,
  useDeleteStore,
  useRenameChain,
  useStores,
  useUpdateStore,
} from "../../api/stores";
import { errorText, isAuthRedirect } from "../../api/client";
import type { Chain, Store } from "../../api/types";
import { ConfirmDialog } from "../../ui/ConfirmDialog";
import c from "../catalog/catalog.module.css";

/** Keep the Store list tidy: rename Stores, group them into Chains, remove Stores; create, rename and remove Chains. */
export function StoresPage() {
  const stores = useStores();
  const chains = useChains();
  const addChain = useAddChain();
  const [chainName, setChainName] = useState("");

  const onAddChain = (e: FormEvent) => {
    e.preventDefault();
    addChain.mutate(chainName, { onSuccess: () => setChainName("") });
  };

  return (
    <section>
      <Link to="/" className={c.back}>
        Home
      </Link>
      <h1 className={c.title}>Stores</h1>

      <h2 className={c.sectionTitle}>Chains</h2>
      <form className={c.card} aria-label="New Chain" onSubmit={onAddChain}>
        <label className={c.field}>
          New Chain name
          <input value={chainName} onChange={(e) => setChainName(e.target.value)} placeholder="Maxi" />
        </label>
        {addChain.isError && <p role="alert" className={c.error}>{errorText(addChain.error)}</p>}
        <div className={c.actions}>
          <button type="submit" className={c.primary} disabled={addChain.isPending || !chainName.trim()}>
            Add Chain
          </button>
        </div>
      </form>
      {chains.data?.length === 0 ? (
        <p className={c.hint}>No Chains yet. A Chain groups the branches of one brand, such as Maxi or IGA.</p>
      ) : (
        <ul className={c.list} aria-label="Chains">
          {chains.data?.map((chain) => (
            <ChainRow key={chain.id} chain={chain} />
          ))}
        </ul>
      )}

      <h2 className={c.sectionTitle}>Your Stores</h2>
      {stores.isError && !isAuthRedirect(stores.error) ? (
        <p role="alert" className={c.error}>We couldn't load your Stores. Please try again.</p>
      ) : stores.data?.length === 0 ? (
        <p className={c.hint}>No Stores yet. Add one when you record a price.</p>
      ) : (
        <ul className={c.list} aria-label="Stores">
          {stores.data?.map((store) => (
            // Keyed on the server's values so the row's edit state restarts when the Store changes under it
            // (for example its Chain was removed), instead of keeping a stale Chain id.
            <StoreRow key={`${store.id}:${store.name}:${store.chainId}`} store={store} chains={chains.data ?? []} />
          ))}
        </ul>
      )}
    </section>
  );
}

function StoreRow({ store, chains }: { store: Store; chains: Chain[] }) {
  const update = useUpdateStore();
  const remove = useDeleteStore();
  const [name, setName] = useState(store.name);
  const [chainId, setChainId] = useState(store.chainId === null ? "" : String(store.chainId));
  const [confirming, setConfirming] = useState(false);
  // The server explains a refused removal (the Store has Sightings).
  const [removeError, setRemoveError] = useState<string | null>(null);

  const changed = name.trim() !== store.name || chainId !== (store.chainId === null ? "" : String(store.chainId));
  const save = (e: FormEvent) => {
    e.preventDefault();
    update.mutate({ id: store.id, name, chainId: chainId === "" ? null : Number(chainId) });
  };
  const confirmRemove = () => {
    setRemoveError(null);
    remove.mutate(store.id, {
      onSuccess: () => setConfirming(false),
      onError: (err) => {
        setConfirming(false);
        setRemoveError(errorText(err));
      },
    });
  };

  return (
    <li className={c.row}>
      <form className={c.itemForm} aria-label={`Edit ${store.name}`} onSubmit={save}>
        <label className={c.field}>
          Name of {store.name}
          <input value={name} onChange={(e) => setName(e.target.value)} />
        </label>
        <label className={c.field}>
          Chain of {store.name}
          <select value={chainId} onChange={(e) => setChainId(e.target.value)}>
            <option value="">No Chain</option>
            {chains.map((chain) => (
              <option key={chain.id} value={chain.id}>
                {chain.name}
              </option>
            ))}
          </select>
        </label>
        {update.isError && <p role="alert" className={c.error}>{errorText(update.error)}</p>}
        {removeError && <p role="alert" className={c.error}>{removeError}</p>}
        <div className={c.actions}>
          <button type="submit" className={c.primary} aria-label={`Save ${store.name}`} disabled={!changed || update.isPending}>
            Save
          </button>
          <button type="button" className={c.danger} aria-label={`Remove ${store.name}`} onClick={() => setConfirming(true)}>
            Remove
          </button>
        </div>
      </form>
      <ConfirmDialog
        open={confirming}
        title={`Remove ${store.name}?`}
        message="This Store will be removed from your list. A Store that still has Sightings cannot be removed."
        confirmLabel="Remove Store"
        busy={remove.isPending}
        onConfirm={confirmRemove}
        onCancel={() => setConfirming(false)}
      />
    </li>
  );
}

function ChainRow({ chain }: { chain: Chain }) {
  const rename = useRenameChain();
  const remove = useDeleteChain();
  const [name, setName] = useState(chain.name);
  const [confirming, setConfirming] = useState(false);

  const save = (e: FormEvent) => {
    e.preventDefault();
    rename.mutate({ id: chain.id, name });
  };

  return (
    <li className={c.row}>
      <form className={c.itemForm} aria-label={`Edit Chain ${chain.name}`} onSubmit={save}>
        <label className={c.field}>
          Chain name {chain.name}
          <input value={name} onChange={(e) => setName(e.target.value)} />
        </label>
        {rename.isError && <p role="alert" className={c.error}>{errorText(rename.error)}</p>}
        <div className={c.actions}>
          <button type="submit" className={c.primary} aria-label={`Save Chain ${chain.name}`} disabled={name.trim() === chain.name || rename.isPending}>
            Save
          </button>
          <button type="button" className={c.danger} aria-label={`Remove Chain ${chain.name}`} onClick={() => setConfirming(true)}>
            Remove
          </button>
        </div>
      </form>
      <ConfirmDialog
        open={confirming}
        title={`Remove ${chain.name}?`}
        message="Its Stores stay on your list, without a Chain."
        confirmLabel="Remove Chain"
        busy={remove.isPending}
        onConfirm={() => remove.mutate(chain.id, { onSuccess: () => setConfirming(false), onError: () => setConfirming(false) })}
        onCancel={() => setConfirming(false)}
      />
    </li>
  );
}
