import { http, HttpResponse } from "msw";
import type { AddUpCheck, ParsedReceipt, PriceBasis, Receipt, ReceiptConfirmation, ReceiptProposal, Store, Trip } from "../api/types";

/** A remembered Receipt name: the Item, or the Item and the basis it was last confirmed per (Package otherwise). */
export type RememberedName = number | { itemId: number; basis: PriceBasis };

/** A Maxi receipt as the reader returns it: milk at the member price, bananas by weight, GST and QST. */
export function parsedReceiptFixture(overrides: Partial<ParsedReceipt> = {}): ParsedReceipt {
  return {
    store: { name: "MAXI #8712", address: "1500 AV LAURIER E, MONTREAL" },
    date: "2026-12-05",
    lines: [
      { text: "NATRL 2% 2L", quantity: 1, price: 5.49, adjustment: { kind: "MemberPrice", text: "PRIX MEMBRE", amount: -0.5 } },
      { text: "BANANES", quantity: 1.234, price: 2.15, adjustment: null },
    ],
    subtotal: 7.14,
    taxes: [
      { name: "TPS", amount: 0.36 },
      { name: "TVQ", amount: 0.71 },
    ],
    total: 8.21,
    itemCount: null,
    ...overrides,
  };
}

export function receiptFixture(overrides: Partial<Receipt> = {}): Receipt {
  return {
    id: 1,
    status: "Queued",
    uploadedAt: "2026-12-05T18:32:00+00:00",
    proposedStoreId: null,
    problem: null,
    parsed: null,
    ...overrides,
  };
}

export const UNREADABLE = "We couldn't read this receipt. Retake the photo flat, whole and in good light, or try again.";

/** What one upload sent: the photo part and the proposed Store, as the server received them. */
export interface ReceivedUpload {
  /** The photo part's declared type (in jsdom its bytes don't survive Node's fetch, so only the part is checked). */
  photoType: string | null;
  proposedStoreId: string | null;
  /** Every form field's name, so a test can see nothing else (such as a position) was sent. */
  fields: string[];
}

export function tripFixture(overrides: Partial<Trip> = {}): Trip {
  return { id: 1, storeId: 1, storeName: "Maxi Laurier", date: "2026-12-05", total: 8.21, receiptId: 1, ...overrides };
}

/**
 * The proposal the server makes for a read receipt, worked out as it does from what was read: the Store picked
 * from GPS at upload (`storeId` overrides it, as a header match would), the date and total, and each line's price
 * paid for one, and the Item and basis remembered for its text.
 */
export function proposalFor(
  receipt: Receipt,
  {
    storeId,
    remembered = {},
    addUp = { lines: null, total: null, count: null, addsUp: null },
  }: { storeId?: number | null; remembered?: Record<string, RememberedName>; addUp?: AddUpCheck } = {},
): ReceiptProposal {
  const parsed = receipt.parsed!;
  return {
    storeId: storeId === undefined ? receipt.proposedStoreId : storeId,
    date: parsed.date,
    subtotal: parsed.subtotal,
    total: parsed.total,
    addUp,
    lines: parsed.lines.map((l) => {
      const name = remembered[l.text];
      const { itemId, basis }: { itemId: number | null; basis: PriceBasis | null } =
        name === undefined ? { itemId: null, basis: null } : typeof name === "number" ? { itemId: name, basis: "Package" } : name;
      if (l.price === null) return { text: l.text, quantity: l.quantity, price: null, itemId, basis };
      const quantity = l.quantity !== null && l.quantity > 0 ? l.quantity : 1;
      const paid = Math.round(((l.price - Math.abs(l.adjustment?.amount ?? 0)) / quantity) * 100) / 100;
      return { text: l.text, quantity: l.quantity, price: paid > 0 ? paid : null, itemId, basis };
    }),
  };
}

/**
 * An in-memory stand-in for the receipts API, like the server: an upload adds a Queued receipt (newest first);
 * `finishReading` plays the background worker; Try again re-queues a Failed receipt; delete removes it.
 * `refuseUploads` answers every upload with that status and detail (the daily limit, say).
 * A Read receipt has a proposal (`proposalFor`; `headerStores` maps a receipt id to the Store its header names;
 * `receiptNames` maps a Store id to the Items (and bases) remembered by line text there, which auto-match for
 * that Store).
 * Confirming one records the body in `confirmations`, marks it Confirmed and adds a Trip (named from `stores`) to
 * `trips`, listed newest first. `refuseConfirmations` answers every confirmation with that status and detail.
 */
export function receiptsApi({
  available = true,
  receipts: initial = [],
  refuseUploads,
  stores = [],
  trips: initialTrips = [],
  headerStores = {},
  receiptNames = {},
  addUps = {},
  refuseConfirmations,
}: {
  available?: boolean;
  receipts?: Receipt[];
  refuseUploads?: { status: number; detail: string };
  stores?: Store[];
  trips?: Trip[];
  headerStores?: Record<number, number | null>;
  receiptNames?: Record<number, Record<string, RememberedName>>;
  addUps?: Record<number, AddUpCheck>;
  refuseConfirmations?: { status: number; detail: string };
} = {}) {
  const receipts: Receipt[] = structuredClone(initial);
  const trips: Trip[] = structuredClone(initialTrips);
  const uploads: ReceivedUpload[] = [];
  const confirmations: { id: number; body: ReceiptConfirmation }[] = [];
  let listReads = 0;
  let nextId = 100;
  let nextTripId = 500;
  const conflict = (detail: string) => HttpResponse.json({ status: 409, detail }, { status: 409 });

  const handlers = [
    http.get("/api/receipts/availability", () => HttpResponse.json({ available })),
    http.get("/api/receipts", () => {
      listReads++;
      return HttpResponse.json(receipts);
    }),
    http.post("/api/receipts", async ({ request }) => {
      const upload = multipartFields(await request.text());
      uploads.push(upload);
      if (refuseUploads) return HttpResponse.json({ status: refuseUploads.status, detail: refuseUploads.detail }, { status: refuseUploads.status });
      const proposed = upload.proposedStoreId;
      const receipt = receiptFixture({ id: nextId++, proposedStoreId: proposed === null ? null : Number(proposed) });
      receipts.unshift(receipt);
      return HttpResponse.json(receipt, { status: 201 });
    }),
    http.post("/api/receipts/:id/try-again", ({ params }) => {
      const receipt = receipts.find((r) => r.id === Number(params.id));
      if (!receipt) return new HttpResponse(null, { status: 404 });
      Object.assign(receipt, { status: "Queued", problem: null });
      return HttpResponse.json(receipt);
    }),
    http.delete("/api/receipts/:id", ({ params }) => {
      const index = receipts.findIndex((r) => r.id === Number(params.id));
      if (index < 0) return new HttpResponse(null, { status: 404 });
      if (receipts[index].status === "Confirmed") return conflict("A confirmed receipt can't be deleted: it is a Trip now.");
      receipts.splice(index, 1);
      return new HttpResponse(null, { status: 204 });
    }),
    http.get("/api/receipts/:id", ({ params }) => {
      const receipt = receipts.find((r) => r.id === Number(params.id));
      return receipt ? HttpResponse.json(receipt) : new HttpResponse(null, { status: 404 });
    }),
    http.get("/api/receipts/:id/proposal", ({ params, request }) => {
      const receipt = receipts.find((r) => r.id === Number(params.id));
      if (!receipt) return new HttpResponse(null, { status: 404 });
      if (receipt.status !== "Read") return conflict("Only a receipt that has been read can be confirmed.");
      const proposed = headerStores[receipt.id] === undefined ? receipt.proposedStoreId : headerStores[receipt.id];
      const chosen = new URL(request.url).searchParams.get("storeId");
      const forStore = chosen === null ? proposed : Number(chosen);
      return HttpResponse.json(
        proposalFor(receipt, { storeId: proposed, remembered: forStore === null ? {} : (receiptNames[forStore] ?? {}), addUp: addUps[receipt.id] }),
      );
    }),
    http.post("/api/receipts/:id/confirm", async ({ params, request }) => {
      const receipt = receipts.find((r) => r.id === Number(params.id));
      if (!receipt) return new HttpResponse(null, { status: 404 });
      const body = (await request.json()) as ReceiptConfirmation;
      confirmations.push({ id: receipt.id, body });
      if (refuseConfirmations)
        return HttpResponse.json({ status: refuseConfirmations.status, detail: refuseConfirmations.detail }, { status: refuseConfirmations.status });
      if (receipt.status !== "Read") return conflict("This receipt is already confirmed.");
      receipt.status = "Confirmed";
      const storeName = stores.find((x) => x.id === body.storeId)?.name ?? "";
      const trip: Trip = { id: nextTripId++, storeId: body.storeId, storeName, date: body.date, total: body.total, receiptId: receipt.id };
      trips.push(trip);
      return HttpResponse.json(trip, { status: 201 });
    }),
    http.get("/api/trips", () =>
      HttpResponse.json([...trips].sort((a, b) => (a.date < b.date ? 1 : a.date > b.date ? -1 : b.id - a.id))),
    ),
  ];

  /** The worker is done with receipt `id`: it was read as `parsed`, or failed with `problem`. */
  const finishReading = (id: number, outcome: { parsed: ParsedReceipt } | { problem: string }) => {
    const receipt = receipts.find((r) => r.id === id)!;
    Object.assign(
      receipt,
      "parsed" in outcome ? { status: "Read", parsed: outcome.parsed, problem: null } : { status: "Failed", parsed: null, problem: outcome.problem },
    );
  };

  return {
    handlers,
    receipts,
    uploads,
    confirmations,
    trips,
    finishReading,
    get listReads() {
      return listReads;
    },
  };
}

/**
 * The parts of a multipart form body. Parsed by hand: jsdom's FormData and Node's request.formData() don't agree on
 * what a File is.
 */
function multipartFields(body: string): ReceivedUpload {
  const parts = body.split(/\r?\n?--[^\r\n]*\r?\n?/).filter((p) => p.includes("Content-Disposition"));
  const fields: string[] = [];
  let photoType: string | null = null;
  let proposedStoreId: string | null = null;
  for (const part of parts) {
    const [head, ...rest] = part.split("\r\n\r\n");
    const name = /name="([^"]+)"/.exec(head)?.[1];
    if (!name) continue;
    fields.push(name);
    if (name === "photo") photoType = /Content-Type: (\S+)/i.exec(head)?.[1] ?? null;
    if (name === "proposedStoreId") proposedStoreId = rest.join("\r\n\r\n").trim();
  }
  return { photoType, proposedStoreId, fields };
}
