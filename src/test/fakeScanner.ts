import type { BarcodeScanner } from "../features/scan/scanner";

/**
 * A stand-in for the camera. `emit(code)` is a barcode read; `failWith` makes the camera unavailable.
 * `running` says whether the camera is on.
 */
export function fakeScanner({ failWith }: { failWith?: string } = {}) {
  let onCode: ((code: string) => void) | null = null;
  const scanner: BarcodeScanner = {
    async start(_video, callback) {
      if (failWith) throw new Error(failWith);
      onCode = callback;
      return () => {
        onCode = null;
      };
    },
  };
  return {
    scanner,
    emit: (code: string) => onCode?.(code),
    get running() {
      return onCode !== null;
    },
  };
}
