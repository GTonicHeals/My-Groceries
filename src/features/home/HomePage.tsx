import { Link } from "react-router";
import { useMe } from "../../api/account";
import { isAuthRedirect, isServerUnreachable } from "../../api/client";
import { useReceiptAvailability } from "../../api/receipts";
import { useTrips } from "../../api/trips";
import { useNoOfflineCopy } from "../offline/useOfflineCopySync";
import s from "./HomePage.module.css";

/**
 * The signed-in home screen: it says who is signed in, or, when the server can't be reached and the phone has
 * no offline copy, that it needs to connect once. Receipts are offered only when the server reads them, and Trips
 * with them or once the account has some.
 */
export function HomePage() {
  const me = useMe();
  // With no network the shell says the saved copy is shown; the account is simply not named.
  const offline = me.isError && isServerUnreachable(me.error);
  const failed = me.isError && !offline && !isAuthRedirect(me.error);
  const noCopy = useNoOfflineCopy(offline);
  // Only on a server that reads receipts. A Trip comes only from a confirmed receipt, so Trips are offered with
  // Receipts, or when reading is off but the account already has some.
  const available = useReceiptAvailability().data?.available;
  const receipts = available === true;
  const earlierTrips = useTrips(available === false).data?.length ?? 0;
  const trips = receipts || earlierTrips > 0;

  return (
    <section>
      <h1 className={s.title}>Home</h1>
      {offline ? (
        noCopy && <p className={s.account}>No saved copy yet — connect once</p>
      ) : failed ? (
        <p role="alert">We couldn't load your account. Please try again.</p>
      ) : (
        <p className={s.account}>
          Signed in as <strong>{me.data?.email ?? "…"}</strong>
        </p>
      )}
      <p>
        <Link to="/record">Record a price</Link>
      </p>
      <p>
        <Link to="/scan">Scan a barcode</Link>
      </p>
      <p>
        <Link to="/products">Products</Link>
      </p>
      {receipts && (
        <p>
          <Link to="/receipts">Receipts</Link>
        </p>
      )}
      {trips && (
        <p>
          <Link to="/trips">Trips</Link>
        </p>
      )}
      <p>
        <Link to="/stores">Stores</Link>
      </p>
      <p>
        <Link to="/settings">Settings</Link>
      </p>
    </section>
  );
}
