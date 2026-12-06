import { Link, Route, Routes } from "react-router";
import { ProductPage } from "./features/catalog/ProductPage";
import { ProductsPage } from "./features/catalog/ProductsPage";
import { HomePage } from "./features/home/HomePage";
import { SettingsPage } from "./features/settings/SettingsPage";
import { RecordPage } from "./features/sightings/RecordPage";
import { AppShell } from "./shell/AppShell";

/** Every screen's route. Feature screens live in src/features/<area>. */
export default function App() {
  return (
    <AppShell>
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/record" element={<RecordPage />} />
        <Route path="/products" element={<ProductsPage />} />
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
