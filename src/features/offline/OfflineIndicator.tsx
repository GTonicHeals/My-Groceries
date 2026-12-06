import { useOfflineCopyShown } from "./status";
import s from "./offline.module.css";

/** "yyyy-MM-dd HH:mm" where the shopper is, like the app's other dates. */
function savedTime(iso: string): string {
  const d = new Date(iso);
  const two = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${two(d.getMonth() + 1)}-${two(d.getDate())} ${two(d.getHours())}:${two(d.getMinutes())}`;
}

/** Says, while it is so, that the screens show the offline copy and how old it is. */
export function OfflineIndicator() {
  const savedAt = useOfflineCopyShown();
  if (savedAt === null) return null;
  return (
    <p role="status" aria-label="Offline" className={s.indicator}>
      Offline — saved copy from {savedTime(savedAt)}
    </p>
  );
}
