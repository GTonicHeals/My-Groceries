import type { AddUpCheck } from "../../api/types";
import c from "../catalog/catalog.module.css";
import { usePriceDisplay } from "../pricing/usePriceDisplay";

/**
 * Whether the reading adds up to the receipt's own totals, as the server worked it out (never recomputed as the
 * lines are edited): a warning for each failed check, asking to check the lines against the photo; a short note
 * when every check that could be made matches; nothing when none could be.
 */
export function AddUpNotice({ addUp }: { addUp: AddUpCheck }) {
  const { money } = usePriceDisplay();
  if (addUp.addsUp === null) return null;
  if (addUp.addsUp) return <p className={c.hint}>Adds up to the receipt&apos;s subtotal</p>;

  const warnings: string[] = [];
  if (addUp.lines && !addUp.lines.matches)
    warnings.push(`The lines come to ${money(addUp.lines.counted)} but the receipt's subtotal is ${money(addUp.lines.printed)}.`);
  if (addUp.total && !addUp.total.matches)
    warnings.push(`The subtotal plus taxes comes to ${money(addUp.total.counted)} but the receipt's total is ${money(addUp.total.printed)}.`);
  if (addUp.count && !addUp.count.matches) {
    const { printed, counted } = addUp.count;
    warnings.push(`${printed} ${printed === 1 ? "article" : "articles"} printed, ${counted} read.`);
  }
  return (
    <div role="alert" className={c.error}>
      {warnings.map((w) => (
        <p key={w}>{w}</p>
      ))}
      <p>Check the lines against the photo.</p>
    </div>
  );
}
