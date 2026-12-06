import { useState, type FormEvent } from "react";
import { errorText } from "../../api/client";
import { useSaveSettings, useSettings } from "../../api/settings";
import type { Settings } from "../../api/types";
import c from "../catalog/catalog.module.css";

/** The settings that shape the Verdict: how far back Sightings count, and how far below Typical a Deal is. */
export function SettingsPage() {
  const settings = useSettings();
  return (
    <section>
      <h1 className={c.title}>Settings</h1>
      {settings.isError ? (
        <p role="alert" className={c.error}>We couldn't load your settings. Please try again.</p>
      ) : settings.data ? (
        <SettingsForm settings={settings.data} />
      ) : null}
    </section>
  );
}

function SettingsForm({ settings }: { settings: Settings }) {
  const save = useSaveSettings();
  const [lookbackDays, setLookbackDays] = useState(String(settings.lookbackDays));
  const [dealMarginPercent, setDealMarginPercent] = useState(String(settings.dealMarginPercent));
  const [saved, setSaved] = useState(false);

  const onSave = (e: FormEvent) => {
    e.preventDefault();
    setSaved(false);
    save.mutate(
      { ...settings, lookbackDays: Number(lookbackDays), dealMarginPercent: Number(dealMarginPercent) },
      { onSuccess: () => setSaved(true) },
    );
  };

  return (
    <form className={c.card} aria-label="Settings" noValidate onSubmit={onSave}>
      <label className={c.field}>
        Lookback window (days)
        <input type="number" inputMode="numeric" min="1" step="1" value={lookbackDays} onChange={(e) => setLookbackDays(e.target.value)} />
      </label>
      <label className={c.field}>
        Deal margin (%)
        <input type="number" inputMode="numeric" min="0" step="1" value={dealMarginPercent} onChange={(e) => setDealMarginPercent(e.target.value)} />
      </label>
      <p className={c.hint}>
        Only prices seen in the lookback window count towards a Verdict. A price is a Deal when it is at least the
        Deal margin below the Typical price.
      </p>
      {save.isError && <p role="alert" className={c.error}>{errorText(save.error)}</p>}
      {saved && <p role="status">Saved</p>}
      <div className={c.actions}>
        <button type="submit" className={c.primary} disabled={save.isPending}>
          Save
        </button>
      </div>
    </form>
  );
}
