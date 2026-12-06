import { useState, type FormEvent } from "react";
import { errorText } from "../../api/client";
import { useSaveSettings, useSettings } from "../../api/settings";
import type { DisplayUnits, Settings } from "../../api/types";
import c from "../catalog/catalog.module.css";

/** The account's settings: how prices are shown, and what shapes the Verdict (the lookback window and the Deal margin). */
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
      <h2 className={c.sectionTitle}>Passkeys</h2>
      <p className={c.hint}>
        Sign in with your fingerprint, face or screen lock instead of your password. Add a passkey on each device you
        shop with.
      </p>
      {/* A server-rendered account page, so a full page load rather than a client route. */}
      <a href="/Account/Manage/Passkeys">Manage passkeys</a>
    </section>
  );
}

function SettingsForm({ settings }: { settings: Settings }) {
  const save = useSaveSettings();
  const [currencySymbol, setCurrencySymbol] = useState(settings.currencySymbol);
  const [displayUnits, setDisplayUnits] = useState<DisplayUnits>(settings.displayUnits);
  const [lookbackDays, setLookbackDays] = useState(String(settings.lookbackDays));
  const [dealMarginPercent, setDealMarginPercent] = useState(String(settings.dealMarginPercent));
  const [myBudgetAddress, setMyBudgetAddress] = useState(settings.myBudgetAddress);
  const [myBudgetCategory, setMyBudgetCategory] = useState(settings.myBudgetCategory);
  const [saved, setSaved] = useState(false);

  const onSave = (e: FormEvent) => {
    e.preventDefault();
    setSaved(false);
    save.mutate(
      {
        currencySymbol,
        displayUnits,
        lookbackDays: Number(lookbackDays),
        dealMarginPercent: Number(dealMarginPercent),
        myBudgetAddress,
        myBudgetCategory,
      },
      { onSuccess: () => setSaved(true) },
    );
  };

  return (
    <form className={c.card} aria-label="Settings" noValidate onSubmit={onSave}>
      <label className={c.field}>
        Currency symbol
        <input type="text" maxLength={5} value={currencySymbol} onChange={(e) => setCurrencySymbol(e.target.value)} />
      </label>
      <label className={c.field}>
        Display units
        <select value={displayUnits} onChange={(e) => setDisplayUnits(e.target.value as DisplayUnits)}>
          <option value="Metric">Metric (per kg, per L)</option>
          <option value="US">US (per lb, per gal)</option>
        </select>
      </label>
      <p className={c.hint}>Prices are shown with this symbol and in these units. Nothing is converted or re-priced.</p>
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
      <label className={c.field}>
        My Budget address
        <input type="url" inputMode="url" placeholder="https://budget.example.com" value={myBudgetAddress} onChange={(e) => setMyBudgetAddress(e.target.value)} />
      </label>
      <label className={c.field}>
        My Budget category
        <input type="text" maxLength={100} placeholder="Groceries" value={myBudgetCategory} onChange={(e) => setMyBudgetCategory(e.target.value)} />
      </label>
      <p className={c.hint}>
        With an address, each Trip gets a "Send to My Budget" link that opens My Budget's Activity page with the Trip
        prefilled. Leave it empty to hide the link. The category is matched by name in My Budget.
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
