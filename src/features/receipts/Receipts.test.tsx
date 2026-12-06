import { act, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { afterEach, describe, expect, it, vi } from "vitest";
import App from "../../App";
import { RECEIPT_POLL_MS } from "../../api/receipts";
import { fakeGeolocation } from "../../test/fakeGeolocation";
import { HERE, maxi, networkDown } from "../../test/offline";
import { parsedReceiptFixture, receiptFixture, receiptsApi, UNREADABLE } from "../../test/receiptsApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

afterEach(() => vi.useRealTimers());

const photo = () => new File([new Uint8Array([0xff, 0xd8, 0xff, 0xe0, 1, 2, 3])], "IMG_20261205_1832.jpg", { type: "image/jpeg" });

function open(api: ReturnType<typeof receiptsApi>, { at = HERE as { latitude: number; longitude: number } | null } = {}) {
  server.use(...api.handlers, http.get("/api/stores", () => HttpResponse.json([maxi()])));
  const gps = at ? fakeGeolocation({ fix: { ...at, accuracy: 10 } }) : fakeGeolocation({ failWith: "denied" });
  renderWithProviders(<App />, { route: "/receipts", geolocator: gps.geolocator });
}

const receiptCard = (name: string) => screen.findByRole("article", { name });

describe("Receipts", () => {
  it("are hidden from Home when this server does not read receipts", async () => {
    renderWithProviders(<App />);

    expect(await screen.findByRole("link", { name: "Products" })).toBeInTheDocument();
    // The availability answer has arrived (and said no) once the account is shown.
    await screen.findByText("sam@example.test");
    expect(screen.queryByRole("link", { name: "Receipts" })).not.toBeInTheDocument();
  });

  it("are offered on Home when this server reads receipts", async () => {
    server.use(...receiptsApi().handlers);

    renderWithProviders(<App />);

    expect(await screen.findByRole("link", { name: "Receipts" })).toHaveAttribute("href", "/receipts");
  });

  it("say receipt reading is turned off when the screen is opened on a server without it", async () => {
    open(receiptsApi({ available: false }));

    expect(await screen.findByText("Receipt reading is turned off on this server.")).toBeInTheDocument();
    expect(screen.queryByLabelText("Choose a photo")).not.toBeInTheDocument();
  });

  it("uploads a chosen photo with the Store picked from GPS, never the position, and shows it waiting to be read", async () => {
    const api = receiptsApi();
    open(api);
    await screen.findByText("Store from your location: Maxi Laurier");

    await userEvent.upload(screen.getByLabelText("Choose a photo"), photo());

    const card = await receiptCard("Receipt #100");
    expect(within(card).getByText("Waiting to be read…")).toBeInTheDocument();
    expect(api.uploads).toHaveLength(1);
    expect(api.uploads[0].proposedStoreId).toBe("1");
    expect(api.uploads[0].fields.sort()).toEqual(["photo", "proposedStoreId"]);
    expect(api.uploads[0].photoType).toBe("image/jpeg");
  });

  it("uploads without a Store when GPS finds none", async () => {
    const api = receiptsApi();
    open(api, { at: null });

    await userEvent.upload(await screen.findByLabelText("Take a photo"), photo());

    await receiptCard("Receipt #100");
    expect(api.uploads[0].fields).toEqual(["photo"]);
  });

  it("shows the status of each receipt and checks again while one is being read", async () => {
    const api = receiptsApi({ receipts: [receiptFixture({ id: 7, status: "Queued" })] });
    vi.useFakeTimers({ toFake: ["setInterval", "clearInterval"] });
    open(api);
    const card = await receiptCard("Receipt #7");
    expect(within(card).getByText("Waiting to be read…")).toBeInTheDocument();

    api.finishReading(7, { parsed: parsedReceiptFixture() });
    await act(() => vi.advanceTimersByTimeAsync(RECEIPT_POLL_MS));

    expect(await within(card).findByText("Read")).toBeInTheDocument();
    const reads = api.listReads;
    await act(() => vi.advanceTimersByTimeAsync(RECEIPT_POLL_MS * 3));
    expect(api.listReads).toBe(reads); // nothing left to wait for
  });

  it("shows what was read: the store header, the date, the lines and the totals", async () => {
    open(receiptsApi({ receipts: [receiptFixture({ id: 7, status: "Read", parsed: parsedReceiptFixture() })] }));

    const card = await receiptCard("Receipt #7");
    expect(within(card).getByText("MAXI #8712")).toBeInTheDocument();
    expect(within(card).getByText("1500 AV LAURIER E, MONTREAL")).toBeInTheDocument();
    expect(within(card).getByText("2026-12-05")).toBeInTheDocument();
    const lines = within(card).getByRole("table", { name: "Lines" });
    const milk = within(lines).getByRole("row", { name: /NATRL 2% 2L/ });
    expect(within(milk).getByText("$5.49")).toBeInTheDocument();
    expect(within(lines).getByText("PRIX MEMBRE")).toBeInTheDocument();
    expect(within(lines).getByText("−$0.50")).toBeInTheDocument();
    const bananas = within(lines).getByRole("row", { name: /BANANES/ });
    expect(within(bananas).getByText("1.234")).toBeInTheDocument();
    expect(within(bananas).getByText("$2.15")).toBeInTheDocument();
    const totals = within(card).getByRole("table", { name: "Totals" });
    expect(within(totals).getByRole("row", { name: "Subtotal $7.14" })).toBeInTheDocument();
    expect(within(totals).getByRole("row", { name: "TPS $0.36" })).toBeInTheDocument();
    expect(within(totals).getByRole("row", { name: "TVQ $0.71" })).toBeInTheDocument();
    expect(within(totals).getByRole("row", { name: "Total $8.21" })).toBeInTheDocument();
  });

  it("says clearly when a receipt couldn't be read, and can try it again", async () => {
    const api = receiptsApi({ receipts: [receiptFixture({ id: 7, status: "Failed", problem: UNREADABLE })] });
    open(api);

    const card = await receiptCard("Receipt #7");
    expect(within(card).getByRole("alert")).toHaveTextContent("couldn't read this receipt. Retake the photo");

    await userEvent.click(within(card).getByRole("button", { name: "Try again" }));

    expect(await within(card).findByText("Waiting to be read…")).toBeInTheDocument();
    expect(within(card).queryByRole("alert")).not.toBeInTheDocument();
  });

  it("deletes a receipt that couldn't be read, after confirming", async () => {
    const api = receiptsApi({ receipts: [receiptFixture({ id: 7, status: "Failed", problem: UNREADABLE })] });
    open(api);

    await userEvent.click(within(await receiptCard("Receipt #7")).getByRole("button", { name: "Delete" }));
    await userEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Delete receipt" }));

    expect(await screen.findByText("No receipts yet.")).toBeInTheDocument();
    expect(api.receipts).toHaveLength(0);
  });

  it("shows why an upload was refused, such as the daily limit", async () => {
    const detail = "You've uploaded 20 receipts today, the most this server allows. Try again tomorrow.";
    open(receiptsApi({ refuseUploads: { status: 429, detail } }));

    await userEvent.upload(await screen.findByLabelText("Choose a photo"), photo());

    expect(await screen.findByRole("alert")).toHaveTextContent(detail);
  });

  it("says uploading needs a connection when there is none, and sends nothing", async () => {
    const api = receiptsApi();
    open(api);
    const choose = await screen.findByLabelText("Choose a photo");
    networkDown();

    await userEvent.upload(choose, photo());

    expect(await screen.findByRole("alert")).toHaveTextContent("You're offline. Uploading a receipt needs a connection.");
    expect(api.uploads).toHaveLength(0);
  });
});
