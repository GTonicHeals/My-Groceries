import type { CutOffs, Measure } from "../../api/types";
import { formatUnitPrice } from "../sightings/format";
import { historySaysPercent, storeSaysPercent } from "./claimedPrice";
import s from "./verdict.module.css";
import { VERDICT_LABEL, verdictFor } from "./verdict";

interface VerdictNoteProps {
  /** The Unit price of the price being entered. */
  unitPrice: number;
  cutOffs: CutOffs;
  measure: Measure;
  currency: string;
  /** The Condition's wording, when the tag has one: shown as a reminder. */
  conditionText?: string;
  /** The tag's claimed regular price and the effective price to compare it with, in the same basis. */
  claimed?: { regularPrice: number; effectivePrice: number };
}

/** The Verdict for the price being entered, with its Unit price, its Condition and where and when it was seen cheapest. */
export function VerdictNote({ unitPrice, cutOffs, measure, currency, conditionText, claimed }: VerdictNoteProps) {
  const verdict = verdictFor(unitPrice, cutOffs);
  const seen = cutOffs.bestPriceSeenAt;
  const history = claimed ? historySaysPercent(cutOffs.typicalPrice, unitPrice) : null;
  return (
    <section aria-label="Verdict" className={`${s.verdict} ${s[verdict]}`}>
      <p className={s.label}>{VERDICT_LABEL[verdict]}</p>
      <p className={s.detail}>Unit price {formatUnitPrice(currency, unitPrice, measure)}</p>
      {conditionText && <p className={s.condition}>Condition: {conditionText}</p>}
      {claimed && (
        <p className={s.detail}>
          Store says save {storeSaysPercent(claimed.regularPrice, claimed.effectivePrice)}%
          {history !== null && `, your history says ${history}%`}
        </p>
      )}
      {seen && cutOffs.bestPriceAtOrBelow !== null && (
        <p className={s.detail}>
          Cheapest seen: {formatUnitPrice(currency, cutOffs.bestPriceAtOrBelow, measure)} at {seen.storeName} on {seen.date}
        </p>
      )}
    </section>
  );
}
