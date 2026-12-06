import { useEffect, useState, type ChangeEvent } from "react";
import { onlineManager } from "@tanstack/react-query";
import { Link } from "react-router";
import { errorText, isAuthRedirect, isServerUnreachable } from "../../api/client";
import { useReceiptAvailability, useReceipts, useUploadReceipt } from "../../api/receipts";
import { useStores } from "../../api/stores";
import c from "../catalog/catalog.module.css";
import { detectStore, type Fix } from "../location/detectStore";
import { useGeolocator } from "../location/geolocation";
import { downsizePhoto } from "./downsizePhoto";
import { ReceiptCard } from "./ReceiptCard";
import s from "./receipts.module.css";

const OFFLINE = "You're offline. Uploading a receipt needs a connection.";

/**
 * Photograph a receipt and have it read in the background: upload a photo (taken or chosen), then follow each
 * receipt's status and see what was read. Only shown on a server that reads receipts.
 */
export function ReceiptsPage() {
  const availability = useReceiptAvailability();

  return (
    <section>
      <Link to="/" className={c.back}>
        Home
      </Link>
      <h1 className={c.title}>Receipts</h1>
      {availability.isError && isServerUnreachable(availability.error) ? (
        <p className={c.hint}>You're offline. Receipts need a connection.</p>
      ) : availability.isError && !isAuthRedirect(availability.error) ? (
        <p role="alert" className={c.error}>
          We couldn't load your receipts. Please try again.
        </p>
      ) : availability.data?.available === false ? (
        <p className={c.hint}>Receipt reading is turned off on this server.</p>
      ) : availability.data?.available ? (
        <>
          <UploadReceipt />
          <ReceiptList />
        </>
      ) : null}
    </section>
  );
}

/**
 * Takes or chooses a photo, shrinks it on the phone and uploads it, with the Store picked from the phone's position
 * if one is near (the position itself stays on the phone).
 */
function UploadReceipt() {
  const stores = useStores();
  const geolocator = useGeolocator();
  const [fix, setFix] = useState<Fix | null>(null);
  const [offline, setOffline] = useState(false);
  const upload = useUploadReceipt();

  useEffect(() => {
    let current = true;
    geolocator.getCurrentPosition().then(
      (position) => current && setFix(position),
      () => {
        /* no position: the receipt's header decides the Store */
      },
    );
    return () => {
      current = false;
    };
  }, [geolocator]);

  const store = fix && stores.data ? detectStore(stores.data, fix) : null;

  const onPhoto = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = ""; // the same photo can be chosen again
    if (!file) return;
    if (!onlineManager.isOnline()) {
      setOffline(true);
      return;
    }
    setOffline(false);
    upload.mutate({ photo: await downsizePhoto(file), proposedStoreId: store?.id ?? null });
  };

  const problem = offline || (upload.isError && isServerUnreachable(upload.error)) ? OFFLINE : upload.isError ? errorText(upload.error) : null;

  return (
    <div className={c.card}>
      <p className={c.hint}>Photograph the whole receipt, flat and in good light. It's read in the background.</p>
      {store && <p className={c.hint}>Store from your location: {store.name}</p>}
      <div className={c.actions}>
        <label className={`${c.primary} ${s.pick}`} aria-disabled={upload.isPending}>
          Take a photo
          <input className={s.file} type="file" accept="image/*" capture="environment" disabled={upload.isPending} onChange={(e) => void onPhoto(e)} />
        </label>
        <label className={`${c.secondary} ${s.pick}`} aria-disabled={upload.isPending}>
          Choose a photo
          <input className={s.file} type="file" accept="image/jpeg,image/png,image/webp" disabled={upload.isPending} onChange={(e) => void onPhoto(e)} />
        </label>
      </div>
      {upload.isPending && <p className={c.hint}>Uploading…</p>}
      {problem && (
        <p role="alert" className={c.error}>
          {problem}
        </p>
      )}
    </div>
  );
}

function ReceiptList() {
  const receipts = useReceipts();

  if (receipts.isError && !isAuthRedirect(receipts.error))
    return (
      <p role="alert" className={c.error}>
        {isServerUnreachable(receipts.error) ? "You're offline. Receipts need a connection." : "We couldn't load your receipts. Please try again."}
      </p>
    );
  if (receipts.data?.length === 0) return <p className={c.hint}>No receipts yet.</p>;
  return (
    <ul className={c.list} aria-label="Receipts">
      {receipts.data?.map((receipt) => (
        <li key={receipt.id}>
          <ReceiptCard receipt={receipt} />
        </li>
      ))}
    </ul>
  );
}
