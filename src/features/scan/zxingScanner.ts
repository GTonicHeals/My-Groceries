import type { BarcodeScanner } from "./scanner";

/** Why the camera cannot be used, in words for the user. */
function cameraProblem(error: unknown): string {
  const name = error instanceof DOMException ? error.name : "";
  if (name === "NotAllowedError" || name === "SecurityError")
    return "Camera access was denied. Allow the camera for this site, or type the barcode.";
  if (name === "NotFoundError" || name === "OverconstrainedError") return "No camera was found. Type the barcode instead.";
  return "The camera could not be started. Type the barcode instead.";
}

/**
 * The real scanner, on @zxing/browser (iOS Safari has no BarcodeDetector). The library is loaded only when the
 * camera is first used, so the rest of the app does not carry it.
 */
export const zxingScanner: BarcodeScanner = {
  async start(video, onCode) {
    if (!navigator.mediaDevices?.getUserMedia)
      throw new Error("This browser cannot use the camera here (it needs a secure connection). Type the barcode instead.");
    try {
      const { BrowserMultiFormatReader } = await import("@zxing/browser");
      const { BarcodeFormat, DecodeHintType } = await import("@zxing/library");
      // Grocery barcodes only: fewer formats to try is faster and rules out misreads as other symbologies.
      const hints = new Map<import("@zxing/library").DecodeHintType, unknown>([
        [DecodeHintType.POSSIBLE_FORMATS, [BarcodeFormat.EAN_13, BarcodeFormat.EAN_8, BarcodeFormat.UPC_A, BarcodeFormat.UPC_E]],
      ]);
      const controls = await new BrowserMultiFormatReader(hints).decodeFromConstraints(
        { video: { facingMode: { ideal: "environment" } } },
        video,
        (result) => {
          if (result) onCode(result.getText());
        },
      );
      return () => controls.stop();
    } catch (error) {
      throw new Error(cameraProblem(error));
    }
  },
};
