import { createContext, useContext, type ReactNode } from "react";
import { zxingScanner } from "./zxingScanner";

/**
 * Reads barcodes from the camera. The one seam to the device: the real adapter (zxingScanner) uses the camera,
 * tests inject a fake that emits a code.
 */
export interface BarcodeScanner {
  /**
   * Starts the camera showing in `video` and calls `onCode` with each barcode read. Resolves to a function that
   * stops it. Rejects with an Error whose message tells the user why the camera cannot be used.
   */
  start(video: HTMLVideoElement, onCode: (code: string) => void): Promise<() => void>;
}

const ScannerContext = createContext<BarcodeScanner>(zxingScanner);

export function BarcodeScannerProvider({ scanner, children }: { scanner: BarcodeScanner; children: ReactNode }) {
  return <ScannerContext.Provider value={scanner}>{children}</ScannerContext.Provider>;
}

export const useBarcodeScanner = () => useContext(ScannerContext);
