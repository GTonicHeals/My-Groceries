import type { ReactElement } from "react";
import { render } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router";
import { BarcodeScannerProvider, type BarcodeScanner } from "../features/scan/scanner";

/**
 * Renders `ui` with the app's providers (a fresh query cache, a router at `route`), as main.tsx does.
 * `scanner` replaces the camera barcode scanner (the one thing a test fakes on the device).
 */
export function renderWithProviders(ui: ReactElement, { route = "/", scanner }: { route?: string; scanner?: BarcodeScanner } = {}) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[route]}>
        {scanner ? <BarcodeScannerProvider scanner={scanner}>{ui}</BarcodeScannerProvider> : ui}
      </MemoryRouter>
    </QueryClientProvider>,
  );
}
