import { Link } from "react-router";
import { useMe } from "../../api/account";
import { isAuthRedirect } from "../../api/client";
import s from "./HomePage.module.css";

/** The signed-in home screen. Empty for now: it says who is signed in. */
export function HomePage() {
  const me = useMe();

  return (
    <section>
      <h1 className={s.title}>Home</h1>
      {me.isError && !isAuthRedirect(me.error) ? (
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
      <p>
        <Link to="/stores">Stores</Link>
      </p>
      <p>
        <Link to="/settings">Settings</Link>
      </p>
    </section>
  );
}
