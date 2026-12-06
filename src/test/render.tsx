import type { ReactElement } from "react";
import { render } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router";
import { GeolocatorProvider, type Geolocator } from "../features/location/geolocation";
import { BarcodeScannerProvider, type BarcodeScanner } from "../features/scan/scanner";

/**
 * Renders `ui` with the app's providers (a fresh query cache, a router at `route`), as main.tsx does.
 * `scanner` and `geolocator` replace the camera barcode scanner and the GPS (the things a test fakes on the device).
 */
export function renderWithProviders(
  ui: ReactElement,
  { route = "/", scanner, geolocator }: { route?: string; scanner?: BarcodeScanner; geolocator?: Geolocator } = {},
) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const withScanner = scanner ? <BarcodeScannerProvider scanner={scanner}>{ui}</BarcodeScannerProvider> : ui;
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[route]}>
        {geolocator ? <GeolocatorProvider geolocator={geolocator}>{withScanner}</GeolocatorProvider> : withScanner}
      </MemoryRouter>
    </QueryClientProvider>,
  );
}
