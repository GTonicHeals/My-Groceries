import { ApiError, isServerUnreachable, readFromServer } from "../../api/client";
import type { Chain, CutOffs, ItemLookup, Product, Settings, Store } from "../../api/types";
import type { OfflineCopy } from "./offlineCopy";
import { statusReporter } from "./status";
import { usableOfflineCopy } from "./sync";

/**
 * Reads that still answer with no network: the server first; when it can't be reached or is too slow to answer
 * (never on a 401 or any other answer), the signed-in account's offline copy, and the screens say they show a saved copy. Without a
 * copy that has the answer, the read fails as it would have.
 */
export async function readThrough<T>(fromServer: () => Promise<T>, fromCopy: (copy: OfflineCopy) => T | undefined): Promise<T> {
  const status = statusReporter();
  try {
    const data = await fromServer();
    status.showingServerData();
    return data;
  } catch (e) {
    if (!isServerUnreachable(e)) throw e;
    const copy = await usableOfflineCopy();
    const data = copy && fromCopy(copy);
    if (data === undefined) throw e;
    status.showingOfflineCopy(copy!.savedAt);
    return data;
  }
}

/** The account's Products with their Items; with `search`, those whose name, or an Item's name or brand, contains it (ignoring case). */
export function readProducts(search: string): Promise<Product[]> {
  const q = search.trim();
  return readThrough(
    () => readFromServer<Product[]>(q ? `/products?q=${encodeURIComponent(q)}` : "/products"),
    (copy) => (q ? copy.products.filter((p) => matches(p, q.toLowerCase())) : copy.products),
  );
}

const matches = (p: Product, text: string) =>
  p.name.toLowerCase().includes(text) ||
  p.items.some((i) => i.name.toLowerCase().includes(text) || (i.brand ?? "").toLowerCase().includes(text));

export const readProduct = (id: number) =>
  readThrough(
    () => readFromServer<Product>(`/products/${id}`),
    (copy) => copy.products.find((p) => p.id === id),
  );

export const readStores = () => readThrough(() => readFromServer<Store[]>("/stores"), (copy) => copy.stores);

export const readChains = () => readThrough(() => readFromServer<Chain[]>("/chains"), (copy) => copy.chains);

export const readSettings = () => readThrough(() => readFromServer<Settings>("/settings"), (copy) => copy.settings);

export const readCutOffs = (productId: number) =>
  readThrough(
    () => readFromServer<CutOffs>(`/products/${productId}/cut-offs`),
    (copy) => copy.cutOffs.find((c) => c.productId === productId),
  );

/** The account's Item with this barcode, with its Product; null when it has none. */
export function lookUpBarcode(barcode: string): Promise<ItemLookup | null> {
  return readThrough(
    async () => {
      try {
        return await readFromServer<ItemLookup>(`/items/by-barcode/${encodeURIComponent(barcode)}`);
      } catch (e) {
        if (e instanceof ApiError && e.status === 404) return null;
        throw e;
      }
    },
    (copy) => findByBarcode(copy, barcode),
  );
}

const BARCODE_MAX_LENGTH = 32;

/** As the server stores barcodes: trimmed, blank is none, and a 12-digit UPC-A as its EAN-13 (a leading 0). */
function normalizeBarcode(barcode: string): string | null {
  const text = barcode.trim();
  if (!text || text.length > BARCODE_MAX_LENGTH) return null;
  return /^[0-9]{12}$/.test(text) ? "0" + text : text;
}

function findByBarcode(copy: OfflineCopy, barcode: string): ItemLookup | null {
  const code = normalizeBarcode(barcode);
  if (code === null) return null;
  for (const product of copy.products) {
    const item = product.items.find((i) => i.barcode === code);
    if (item) return { item, product: { id: product.id, name: product.name, measure: product.measure } };
  }
  return null;
}
