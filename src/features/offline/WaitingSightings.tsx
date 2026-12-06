import { useId } from "react";
import { usePriceDisplay } from "../pricing/usePriceDisplay";
import { removeQueued, type QueuedSighting } from "./sightingQueue";
import s from "./offline.module.css";

/** The Sightings saved with no connection that the server doesn't have yet; nothing when there are none. */
export function WaitingSightings({ entries }: { entries: QueuedSighting[] }) {
  return entries.length > 0 ? <WaitingList entries={entries} /> : null;
}

function WaitingList({ entries }: { entries: QueuedSighting[] }) {
  const price = usePriceDisplay();
  const titleId = useId();
  return (
    <section aria-labelledby={titleId} className={s.waiting}>
      <h2 id={titleId} className={s.waitingTitle}>
        Waiting to send ({entries.length})
      </h2>
      <ul className={s.waitingList}>
        {entries.map((e) => (
          <li key={e.seq}>
            {e.itemName} at {e.storeName}: {price.tagPrice(e.sighting.price, e.sighting.basis)}
            {e.problem !== null && (
              <span className={s.problem}>
                <span>Needs attention: {e.problem}</span>
                <button type="button" className={s.discard} onClick={() => void removeQueued(e.seq)}>
                  Discard
                </button>
              </span>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}
