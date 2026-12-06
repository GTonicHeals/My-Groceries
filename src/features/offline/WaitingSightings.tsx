import { useId } from "react";
import { usePriceDisplay } from "../pricing/usePriceDisplay";
import { markWaiting, removeQueued, type QueuedSighting } from "./sightingQueue";
import s from "./offline.module.css";

interface Props {
  entries: QueuedSighting[];
  /** Sends the waiting Sightings now (after one is tried again). */
  onTryAgain(): void;
}

/**
 * The Sightings saved with no connection that the server doesn't have yet; nothing when there are none. One the
 * server refused can be tried again (in its place in the order) or discarded.
 */
export function WaitingSightings({ entries, onTryAgain }: Props) {
  return entries.length > 0 ? <WaitingList entries={entries} onTryAgain={onTryAgain} /> : null;
}

function WaitingList({ entries, onTryAgain }: Props) {
  const price = usePriceDisplay();
  const titleId = useId();
  const tryAgain = async (seq: number) => {
    await markWaiting(seq);
    onTryAgain();
  };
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
                <button type="button" className={s.discard} onClick={() => void tryAgain(e.seq)}>
                  Try again
                </button>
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
