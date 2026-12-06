import { Link } from "react-router";
import { isAuthRedirect, isServerUnreachable } from "../../api/client";
import { useSettings } from "../../api/settings";
import { useTrips } from "../../api/trips";
import c from "../catalog/catalog.module.css";
import { usePriceDisplay } from "../pricing/usePriceDisplay";
import { myBudgetLink } from "./myBudgetLink";
import s from "./trips.module.css";

/** The account's Trips, newest first: where, when, and what was paid with taxes. A Trip comes from a confirmed receipt. */
export function TripsPage() {
  const trips = useTrips();
  const { money } = usePriceDisplay();
  const settings = useSettings().data;

  return (
    <section>
      <Link to="/" className={c.back}>
        Home
      </Link>
      <h1 className={c.title}>Trips</h1>
      {trips.isError && !isAuthRedirect(trips.error) ? (
        <p role="alert" className={c.error}>
          {isServerUnreachable(trips.error) ? "You're offline. Trips need a connection." : "We couldn't load your Trips. Please try again."}
        </p>
      ) : trips.data?.length === 0 ? (
        <p className={c.hint}>No Trips yet. Confirm a read receipt to add one.</p>
      ) : trips.data ? (
        <ul className={c.list} aria-label="Trips">
          {trips.data.map((trip) => {
            const budget = settings ? myBudgetLink(settings.myBudgetAddress, settings.myBudgetCategory, trip) : null;
            return (
              <li key={trip.id} className={c.row}>
                <span className={s.trip}>
                  <span className={c.rowName}>{trip.storeName}</span>
                  <span className={c.meta}>{trip.date}</span>
                  {budget && (
                    <a href={budget} target="_blank" rel="noopener noreferrer">
                      Send to My Budget
                    </a>
                  )}
                </span>
                <span className={s.total}>{money(trip.total)}</span>
              </li>
            );
          })}
        </ul>
      ) : null}
    </section>
  );
}
