import { http, HttpResponse } from "msw";
import type { ParsedReceipt, Receipt } from "../api/types";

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

/**
 * An in-memory stand-in for the receipts API, like the server: an upload adds a Queued receipt (newest first);
 * `finishReading` plays the background worker; Try again re-queues a Failed receipt; delete removes it.
 * `refuseUploads` answers every upload with that status and detail (the daily limit, say).
 */
export function receiptsApi({
  available = true,
  receipts: initial = [],
  refuseUploads,
}: {
  available?: boolean;
  receipts?: Receipt[];
  refuseUploads?: { status: number; detail: string };
} = {}) {
  const receipts: Receipt[] = structuredClone(initial);
  const uploads: ReceivedUpload[] = [];
  let listReads = 0;
  let nextId = 100;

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
      receipts.splice(index, 1);
      return new HttpResponse(null, { status: 204 });
    }),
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
