import type { CutOffs, Measure } from "../../api/types";
import { formatUnitPrice } from "../sightings/format";
import s from "./verdict.module.css";
import { VERDICT_LABEL, verdictFor } from "./verdict";

interface VerdictNoteProps {
  /** The Unit price of the price being entered. */
  unitPrice: number;
  cutOffs: CutOffs;
  measure: Measure;
  currency: string;
}

/** The Verdict for the price being entered, with its Unit price and where and when it was seen cheapest. */
export function VerdictNote({ unitPrice, cutOffs, measure, currency }: VerdictNoteProps) {
  const verdict = verdictFor(unitPrice, cutOffs);
  const seen = cutOffs.bestPriceSeenAt;
  return (
    <section aria-label="Verdict" className={`${s.verdict} ${s[verdict]}`}>
      <p className={s.label}>{VERDICT_LABEL[verdict]}</p>
      <p className={s.detail}>Unit price {formatUnitPrice(currency, unitPrice, measure)}</p>
      {seen && cutOffs.bestPriceAtOrBelow !== null && (
        <p className={s.detail}>
          Cheapest seen: {formatUnitPrice(currency, cutOffs.bestPriceAtOrBelow, measure)} at {seen.storeName} on {seen.date}
        </p>
      )}
    </section>
  );
}
