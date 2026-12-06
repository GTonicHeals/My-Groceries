/** The longest side, in pixels, a receipt photo is sent at: enough for the reader, far smaller than a camera's. */
export const MAX_PHOTO_EDGE = 2000;

const JPEG_QUALITY = 0.85;

/** The size an image of `width` × `height` is drawn at so its longest side is at most `maxEdge` (never enlarged). */
export function fitWithin(width: number, height: number, maxEdge: number): { width: number; height: number } {
  const scale = Math.min(1, maxEdge / Math.max(width, height));
  return { width: Math.round(width * scale), height: Math.round(height * scale) };
}

/**
 * The photo as a JPEG at most MAX_PHOTO_EDGE pixels on its longest side, made on the phone before upload. When
 * the browser can't decode or redraw it, the photo is sent as chosen (the server still checks its type and size).
 */
export async function downsizePhoto(photo: Blob): Promise<Blob> {
  if (typeof createImageBitmap !== "function" || typeof document === "undefined") return photo;
  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(photo, { imageOrientation: "from-image" });
  } catch {
    return photo;
  }
  try {
    const size = fitWithin(bitmap.width, bitmap.height, MAX_PHOTO_EDGE);
    const canvas = document.createElement("canvas");
    canvas.width = size.width;
    canvas.height = size.height;
    const context = canvas.getContext("2d");
    if (!context) return photo;
    context.drawImage(bitmap, 0, 0, size.width, size.height);
    const jpeg = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, "image/jpeg", JPEG_QUALITY));
    return jpeg ?? photo;
  } finally {
    bitmap.close();
  }
}
