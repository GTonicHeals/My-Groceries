import { Link, Route, Routes } from "react-router";
import { ProductPage } from "./features/catalog/ProductPage";
import { ProductsPage } from "./features/catalog/ProductsPage";
import { HomePage } from "./features/home/HomePage";
import { ConfirmReceiptPage } from "./features/receipts/ConfirmReceiptPage";
import { ReceiptsPage } from "./features/receipts/ReceiptsPage";
import { ScanPage } from "./features/scan/ScanPage";
import { SettingsPage } from "./features/settings/SettingsPage";
import { RecordPage } from "./features/sightings/RecordPage";
import { StoresPage } from "./features/stores/StoresPage";
import { TripsPage } from "./features/trips/TripsPage";
import { AppShell } from "./shell/AppShell";

/** Every screen's route. Feature screens live in src/features/<area>. */
export default function App() {
  return (
    <AppShell>
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/record" element={<RecordPage />} />
        <Route path="/scan" element={<ScanPage />} />
        <Route path="/products" element={<ProductsPage />} />
        <Route path="/stores" element={<StoresPage />} />
        <Route path="/receipts" element={<ReceiptsPage />} />
        <Route path="/receipts/:id/confirm" element={<ConfirmReceiptPage />} />
        <Route path="/trips" element={<TripsPage />} />
        <Route path="/settings" element={<SettingsPage />} />
        <Route path="/products/:id" element={<ProductPage />} />
        <Route
          path="*"
          element={
            <section>
              <h1>Page not found</h1>
              <Link to="/">Back to home</Link>
            </section>
          }
        />
      </Routes>
    </AppShell>
  );
}
