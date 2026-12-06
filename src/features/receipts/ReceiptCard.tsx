import { useId, useState } from "react";
import { Link } from "react-router";
import { errorText } from "../../api/client";
import { useDeleteReceipt, useTryReceiptAgain } from "../../api/receipts";
import type { ParsedReceipt, Receipt, ReceiptStatus } from "../../api/types";
import { ConfirmDialog } from "../../ui/ConfirmDialog";
import c from "../catalog/catalog.module.css";
import { usePriceDisplay } from "../pricing/usePriceDisplay";
import s from "./receipts.module.css";

const STATUS_TEXT: Record<ReceiptStatus, string> = {
  Queued: "Waiting to be read…",
  Read: "Read",
  Failed: "Couldn't be read",
  Confirmed: "Confirmed",
};

const quantity = new Intl.NumberFormat("en", { maximumFractionDigits: 3, useGrouping: false });

/** One receipt: its status, then what was read (Read) or why it couldn't be (Failed), with Try again and Delete. */
export function ReceiptCard({ receipt }: { receipt: Receipt }) {
  const headingId = useId();
  const tryAgain = useTryReceiptAgain();
  const remove = useDeleteReceipt();
  const [confirming, setConfirming] = useState(false);
  const error = tryAgain.error ?? remove.error;

  return (
    <article className={c.card} aria-labelledby={headingId}>
      <div className={s.header}>
        <h2 id={headingId} className={c.cardTitle}>
          Receipt #{receipt.id}
        </h2>
        <span className={s[receipt.status]}>{STATUS_TEXT[receipt.status]}</span>
      </div>
      <span className={c.meta}>Uploaded {new Date(receipt.uploadedAt).toLocaleString()}</span>
      {receipt.status === "Failed" && receipt.problem && (
        <p role="alert" className={c.error}>
          {receipt.problem}
        </p>
      )}
      {receipt.parsed && <ReadResult parsed={receipt.parsed} />}
      {/* A confirmed receipt is a Trip now: nothing left to do with it. */}
      {receipt.status !== "Confirmed" && (
        <div className={c.actions}>
          {receipt.status === "Read" && (
            <Link to={`/receipts/${receipt.id}/confirm`} className={c.primary}>
              Confirm
            </Link>
          )}
          {receipt.status === "Failed" && (
            <button type="button" className={c.primary} disabled={tryAgain.isPending} onClick={() => tryAgain.mutate(receipt.id)}>
              Try again
            </button>
          )}
          <button type="button" className={c.danger} onClick={() => setConfirming(true)}>
            Delete
          </button>
        </div>
      )}
      {error && (
        <p role="alert" className={c.error}>
          {errorText(error)}
        </p>
      )}
      <ConfirmDialog
        open={confirming}
        title="Delete this receipt?"
        message="Its photo is deleted too."
        confirmLabel="Delete receipt"
        busy={remove.isPending}
        onConfirm={() => remove.mutate(receipt.id, { onSettled: () => setConfirming(false) })}
        onCancel={() => setConfirming(false)}
      />
    </article>
  );
}

/** What the reader read off the photo, as printed: store header, date, lines, then subtotal, taxes and total. */
function ReadResult({ parsed }: { parsed: ParsedReceipt }) {
  const { money } = usePriceDisplay();
  const amount = (value: number | null) => (value === null ? "—" : money(value));
  const signed = (value: number) => (value < 0 ? `−${money(-value)}` : `+${money(value)}`);

  return (
    <div className={s.read}>
      <p className={s.store}>
        <strong>{parsed.store.name ?? "Store not read"}</strong>
        {parsed.store.address && <span className={c.meta}>{parsed.store.address}</span>}
      </p>
      <p className={c.meta}>{parsed.date ?? "Date not read"}</p>
      <table className={s.table} aria-label="Lines">
        <thead>
          <tr>
            <th scope="col">Line</th>
            <th scope="col">Qty</th>
            <th scope="col">Price</th>
          </tr>
        </thead>
        <tbody>
          {parsed.lines.flatMap((line, i) => [
            <tr key={i}>
              <td>{line.text}</td>
              <td>{line.quantity === null ? "—" : quantity.format(line.quantity)}</td>
              <td>{amount(line.price)}</td>
            </tr>,
            line.adjustment && (
              <tr key={`${i}-adjustment`} className={s.adjustment}>
                <td>{line.adjustment.text ?? (line.adjustment.kind === "MemberPrice" ? "Member price" : "Discount")}</td>
                <td />
                <td>{signed(line.adjustment.amount)}</td>
              </tr>
            ),
          ])}
        </tbody>
      </table>
      <table className={s.table} aria-label="Totals">
        <tbody>
          <tr>
            <th scope="row">Subtotal</th>
            <td>{amount(parsed.subtotal)}</td>
          </tr>
          {parsed.taxes.map((tax, i) => (
            <tr key={i}>
              <th scope="row">{tax.name}</th>
              <td>{money(tax.amount)}</td>
            </tr>
          ))}
          <tr className={s.total}>
            <th scope="row">Total</th>
            <td>{amount(parsed.total)}</td>
          </tr>
        </tbody>
      </table>
    </div>
  );
}
