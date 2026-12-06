import { useEffect, useRef, useState, type FormEvent } from "react";
import { useNavigate } from "react-router";
import { api, ApiError, errorText } from "../../api/client";
import type { ItemLookup } from "../../api/types";
import c from "../catalog/catalog.module.css";
import { AssignBarcode } from "./AssignBarcode";
import { recordPathFor } from "./recordPath";
import { useBarcodeScanner } from "./scanner";
import s from "./scan.module.css";

/**
 * Scan to a Verdict. The camera reads a barcode (or the user types it when the camera cannot be used); a known
 * barcode goes straight to price entry for its Item, an unknown one is assigned to an Item once.
 */
export function ScanPage() {
  const navigate = useNavigate();
  const scanner = useBarcodeScanner();
  const video = useRef<HTMLVideoElement>(null);
  const [cameraProblem, setCameraProblem] = useState<string | null>(null);
  const [typed, setTyped] = useState("");
  const [looking, setLooking] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const [unknown, setUnknown] = useState<string | null>(null);

  // True while a barcode read by the camera is being handled; cleared when the lookup fails so the next scan counts.
  const handled = useRef(false);
  const lookUp = async (code: string) => {
    setLooking(true);
    setProblem(null);
    try {
      const found = await api<ItemLookup>(`/items/by-barcode/${encodeURIComponent(code)}`);
      navigate(recordPathFor(found.product.id, found.item.id));
    } catch (e) {
      if (e instanceof ApiError && e.status === 404) setUnknown(code);
      else setProblem(errorText(e));
      handled.current = false;
      setLooking(false);
    }
  };
  const lookUpRef = useRef(lookUp);
  lookUpRef.current = lookUp;

  // The camera runs only while no barcode is being handled; leaving the page turns it off.
  const scanning = unknown === null;
  useEffect(() => {
    if (!scanning || !video.current) return;
    let stop: (() => void) | undefined;
    let cancelled = false;
    handled.current = false;
    scanner
      .start(video.current, (code) => {
        if (handled.current) return;
        handled.current = true;
        void lookUpRef.current(code);
      })
      .then((stopCamera) => {
        if (cancelled) stopCamera();
        else stop = stopCamera;
      })
      .catch((e: unknown) => {
        if (!cancelled) setCameraProblem(e instanceof Error ? e.message : "The camera could not be started. Type the barcode instead.");
      });
    return () => {
      cancelled = true;
      stop?.();
    };
  }, [scanner, scanning]);

  const onTyped = (e: FormEvent) => {
    e.preventDefault();
    if (!typed.trim()) return setProblem("Type the barcode.");
    void lookUp(typed.trim());
  };

  if (unknown !== null) return <AssignBarcode barcode={unknown} onCancel={() => setUnknown(null)} />;

  return (
    <section>
      <h1 className={c.title}>Scan a barcode</h1>
      <div className={c.card}>
        {cameraProblem ? (
          <p role="alert" className={c.error}>{cameraProblem}</p>
        ) : (
          <video ref={video} className={s.video} muted playsInline aria-label="Camera" />
        )}
        <form onSubmit={onTyped} aria-label="Type a barcode" className={s.typed}>
          <label className={c.field}>
            Barcode
            <input inputMode="numeric" value={typed} onChange={(e) => setTyped(e.target.value)} />
          </label>
          <button type="submit" className={c.primary} disabled={looking}>
            Look up
          </button>
        </form>
        {problem && <p role="alert" className={c.error}>{problem}</p>}
      </div>
    </section>
  );
}
