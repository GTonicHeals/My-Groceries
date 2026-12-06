import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { errorText } from "../../api/client";
import { useAddStoreAt, useSetStorePosition } from "../../api/stores";
import type { Store } from "../../api/types";
import c from "../catalog/catalog.module.css";
import s from "../sightings/sightings.module.css";
import { detectStore, isAccurate, type Fix } from "./detectStore";
import { LocationError, useGeolocator, type LocationFailure } from "./geolocation";

interface StoreFromGpsProps {
  /** The Stores to detect among; wherever the list comes from. Undefined while it loads. */
  stores: readonly Store[] | undefined;
  /** The chosen Store's id, or "" for none. */
  value: string;
  onChange(id: string): void;
}

type Reading = { state: "locating" } | { state: "failed"; reason: LocationFailure } | { state: "fixed"; fix: Fix };

const FAILURE_TEXT: Record<LocationFailure, string> = {
  denied: "Location is blocked for this site, so choose the Store from the list.",
  unavailable: "Your location is not available, so choose the Store from the list.",
  timeout: "Your location took too long, so choose the Store from the list.",
};

/**
 * Picks the Store the user is standing in from the phone's position, on the phone. The position lives only in
 * this component's state: it is sent nowhere except as the position of a Store the user names here, or one
 * they ask to save the spot as the position of.
 */
export function StoreFromGps({ stores, value, onChange }: StoreFromGpsProps) {
  const geolocator = useGeolocator();
  const [reading, setReading] = useState<Reading>({ state: "locating" });
  const [attempt, setAttempt] = useState(0);
  const [pickedName, setPickedName] = useState<string | null>(null);
  const [name, setName] = useState("");
  const addStoreAt = useAddStoreAt();
  const setPosition = useSetStorePosition();
  const detectedFor = useRef<Fix | null>(null);

  useEffect(() => {
    let current = true;
    setReading({ state: "locating" });
    geolocator.getCurrentPosition().then(
      (fix) => current && setReading({ state: "fixed", fix }),
      (error) => current && setReading({ state: "failed", reason: error instanceof LocationError ? error.reason : "unavailable" }),
    );
    return () => {
      current = false;
    };
  }, [geolocator, attempt]);

  const fix = reading.state === "fixed" ? reading.fix : null;
  const accurate = fix !== null && isAccurate(fix);
  const nearby = fix && stores ? detectStore(stores, fix) : null;

  // Preselect once per fix, and never over a Store the user already chose.
  useEffect(() => {
    if (!fix || !stores || detectedFor.current === fix) return;
    detectedFor.current = fix;
    if (nearby && value === "") {
      onChange(String(nearby.id));
      setPickedName(nearby.name);
    }
  }, [fix, stores, nearby, value, onChange]);

  const nameHere = () => {
    if (!fix || !name.trim()) return;
    addStoreAt.mutate(
      { name, latitude: fix.latitude, longitude: fix.longitude },
      {
        onSuccess: (store) => {
          setName("");
          setPickedName(null);
          onChange(String(store.id));
        },
      },
    );
  };
  const onNameKey = (e: KeyboardEvent) => {
    if (e.key !== "Enter") return;
    e.preventDefault(); // Enter names the Store, it does not save the price
    nameHere();
  };

  const chosen = stores?.find((x) => String(x.id) === value);
  const canSaveSpot = fix !== null && accurate && chosen !== undefined && chosen.latitude === null;

  return (
    <div className={s.storePicker} aria-live="polite">
      {reading.state === "locating" && <p className={c.hint}>Finding your location…</p>}
      {reading.state === "failed" && (
        <p className={c.hint}>
          {FAILURE_TEXT[reading.reason]}{" "}
          <button type="button" className={c.secondary} onClick={() => setAttempt((n) => n + 1)}>
            Try again
          </button>
        </p>
      )}
      {fix && !accurate && (
        <p className={c.hint}>
          Your location is only accurate to {Math.round(fix.accuracy)} m, so choose the Store from the list.{" "}
          <button type="button" className={c.secondary} onClick={() => setAttempt((n) => n + 1)}>
            Try again
          </button>
        </p>
      )}
      {accurate && nearby && pickedName === nearby.name && value === String(nearby.id) && (
        <p className={c.hint}>Picked {nearby.name} from your location.</p>
      )}
      {accurate && stores && !nearby && (
        <>
          <p className={c.hint}>No Store you know is near you.</p>
          <div className={s.addStore}>
            <input
              aria-label="Name of the Store you are in"
              placeholder="Name the Store you are in"
              value={name}
              onChange={(e) => setName(e.target.value)}
              onKeyDown={onNameKey}
            />
            <button type="button" className={c.secondary} disabled={addStoreAt.isPending || !name.trim()} onClick={nameHere}>
              Name this Store
            </button>
          </div>
          {addStoreAt.isError && <p role="alert" className={c.error}>{errorText(addStoreAt.error)}</p>}
        </>
      )}
      {canSaveSpot && (
        <>
          <button
            type="button"
            className={c.secondary}
            disabled={setPosition.isPending}
            onClick={() => setPosition.mutate({ id: chosen.id, latitude: fix.latitude, longitude: fix.longitude })}
          >
            Save this spot as {chosen.name}&apos;s position
          </button>
          {setPosition.isError && <p role="alert" className={c.error}>{errorText(setPosition.error)}</p>}
        </>
      )}
    </div>
  );
}
