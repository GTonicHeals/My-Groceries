import { useState, type FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router";
import { errorText, isAuthRedirect, isServerUnreachable } from "../../api/client";
import { useProducts } from "../../api/catalog";
import { useConfirmReceipt, useReceipt, useReceiptProposal } from "../../api/receipts";
import { useStores } from "../../api/stores";
import type { MatchedLine, ReceiptProposal, Store } from "../../api/types";
import c from "../catalog/catalog.module.css";
import { AddUpNotice } from "./AddUpNotice";
import { ReceiptLineMatch, defaultBasis, type LineMatch } from "./ReceiptLineMatch";
import s from "./receipts.module.css";

/**
 * Confirm a read receipt into a Trip: check the Store, date and total proposed from it, match each line to an
 * Item or leave it skipped, and save it all in one write. Nothing is saved before Confirm.
 */
export function ConfirmReceiptPage() {
  const id = Number(useParams().id);
  const receipt = useReceipt(id);
  const proposal = useReceiptProposal(id, receipt.data?.status === "Read");
  const stores = useStores();
  const failed = [receipt, proposal, stores].find((q) => q.isError && !isAuthRedirect(q.error));

  return (
    <section>
      <Link to="/receipts" className={c.back}>
        Receipts
      </Link>
      <h1 className={c.title}>Confirm receipt #{id}</h1>
      {failed ? (
        <p role="alert" className={c.error}>
          {isServerUnreachable(failed.error) ? "You're offline. Confirming a receipt needs a connection." : errorText(failed.error)}
        </p>
      ) : receipt.data && receipt.data.status !== "Read" ? (
        <p className={c.hint}>
          {receipt.data.status === "Confirmed" ? "This receipt is already confirmed." : "Only a receipt that has been read can be confirmed."}
        </p>
      ) : proposal.data && stores.data ? (
        <ConfirmForm receiptId={id} proposal={proposal.data} stores={stores.data} />
      ) : null}
    </section>
  );
}

interface ConfirmFormProps {
  receiptId: number;
  proposal: ReceiptProposal;
  stores: Store[];
}

function ConfirmForm({ receiptId, proposal, stores }: ConfirmFormProps) {
  const navigate = useNavigate();
  const confirm = useConfirmReceipt();
  const [storeId, setStoreId] = useState(proposal.storeId === null ? "" : String(proposal.storeId));
  const [date, setDate] = useState(proposal.date ?? "");
  const [total, setTotal] = useState(proposal.total === null ? "" : String(proposal.total));
  // What the user did to each line (matched, changed, skipped). A line they have not touched follows the
  // auto-match for the chosen Store, which changes with the Store.
  const [edits, setEdits] = useState<Record<number, LineMatch | null>>({});
  const chosen = storeId === "" ? undefined : Number(storeId);
  const suggestions = useReceiptProposal(receiptId, chosen !== undefined, chosen === proposal.storeId ? undefined : chosen);
  const products = useProducts("");
  const matches = proposal.lines.map((_, i): LineMatch | null => {
    if (i in edits) return edits[i];
    const suggested = suggestions.data?.lines[i];
    if (!suggested || suggested.itemId === null) return null;
    const product = products.data?.find((p) => p.items.some((item) => item.id === suggested.itemId));
    const item = product?.items.find((it) => it.id === suggested.itemId);
    if (!product || !item) return null;
    const price = suggested.price === null ? "" : String(suggested.price);
    return { item, product, price, basis: suggested.basis ?? defaultBasis(suggested, product, item), auto: true };
  });
  const [problem, setProblem] = useState<string | null>(null);

  const onConfirm = (e: FormEvent) => {
    e.preventDefault();
    const paid = Number(total);
    if (!storeId) return setProblem("Choose a Store.");
    if (!date) return setProblem("Enter the date.");
    if (total.trim() === "" || !(paid >= 0)) return setProblem("Enter the total with taxes.");
    const lines: MatchedLine[] = [];
    for (const [line, match] of matches.entries()) {
      if (!match) continue;
      const price = Number(match.price);
      if (match.price.trim() === "" || !(price > 0)) return setProblem(`Enter the price paid for ${proposal.lines[line].text}.`);
      lines.push({ line, itemId: match.item.id, price, basis: match.basis });
    }
    setProblem(null);
    confirm.mutate(
      { id: receiptId, confirmation: { storeId: Number(storeId), date, total: paid, lines } },
      { onSuccess: () => navigate("/trips") },
    );
  };

  return (
    <form className={c.card} aria-label="Confirm receipt" onSubmit={onConfirm}>
      <label className={c.field}>
        Store
        <select value={storeId} onChange={(e) => setStoreId(e.target.value)}>
          <option value="">Choose a Store</option>
          {stores.map((store) => (
            <option key={store.id} value={store.id}>
              {store.name}
            </option>
          ))}
        </select>
      </label>
      <label className={c.field}>
        Date
        <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
      </label>
      <label className={c.field}>
        Total with taxes
        <input type="number" inputMode="decimal" min="0" step="0.01" value={total} onChange={(e) => setTotal(e.target.value)} />
      </label>
      <h2 className={c.sectionTitle}>Lines</h2>
      <AddUpNotice addUp={proposal.addUp} />
      <p className={c.hint}>Find the Item for each line you want in your history. Lines left skipped are not saved.</p>
      <div className={s.lines}>
        {proposal.lines.map((line, i) => (
          <ReceiptLineMatch
            key={i}
            line={line}
            match={matches[i]}
            onChange={(match) => setEdits((all) => ({ ...all, [i]: match }))}
          />
        ))}
      </div>
      {problem && (
        <p role="alert" className={c.error}>
          {problem}
        </p>
      )}
      {confirm.isError && (
        <p role="alert" className={c.error}>
          {errorText(confirm.error)}
        </p>
      )}
      <div className={c.actions}>
        <button type="submit" className={c.primary} disabled={confirm.isPending}>
          Confirm receipt
        </button>
      </div>
    </form>
  );
}
