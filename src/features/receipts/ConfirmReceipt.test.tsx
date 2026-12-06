import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import App from "../../App";
import type { CutOffs } from "../../api/types";
import { itemFixture, productFixture } from "../../test/catalogApi";
import { cutOffsFixture } from "../../test/cutOffsApi";
import { fakeGeolocation } from "../../test/fakeGeolocation";
import { accountApi, maxi, milk, savedOfflineCopy } from "../../test/offline";
import { parsedReceiptFixture, receiptFixture, receiptsApi, tripFixture } from "../../test/receiptsApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { storeFixture } from "../../test/sightingsApi";

const iga = () => storeFixture({ id: 2, name: "IGA Duchemin" });
const bananas = () =>
  productFixture({
    id: 2,
    name: "Bananas",
    measure: "Weight",
    items: [itemFixture({ id: 21, productId: 2, name: "Bananas", brand: null, soldAs: "Weight", packageSize: 1 })],
  });
/** Receipt #7, read: Natrel milk at the member price and bananas by weight, total 8.21. */
const readReceipt = () => receiptFixture({ id: 7, status: "Read", parsed: parsedReceiptFixture() });

function open(
  options: Parameters<typeof receiptsApi>[0] = {},
  { route = "/receipts/7/confirm", cutOffs }: { route?: string; cutOffs?: CutOffs[] } = {},
) {
  accountApi("sam", { products: [milk(), bananas()], stores: [maxi(), iga()], cutOffs });
  const api = receiptsApi({ receipts: [readReceipt()], stores: [maxi(), iga()], ...options });
  server.use(...api.handlers);
  renderWithProviders(<App />, { route, geolocator: fakeGeolocation({ failWith: "denied" }).geolocator });
  return api;
}

const line = (text: string) => screen.findByRole("group", { name: text });

async function match(text: string, search: string, itemName: string) {
  const group = await line(text);
  await userEvent.type(within(group).getByLabelText("Find an Item"), search);
  await userEvent.click(await within(group).findByRole("button", { name: new RegExp(itemName) }));
  return group;
}

const confirm = () => userEvent.click(screen.getByRole("button", { name: "Confirm receipt" }));

describe("Confirming a receipt", () => {
  it("is offered on a read receipt's card", async () => {
    open({}, { route: "/receipts" });

    const card = await screen.findByRole("article", { name: "Receipt #7" });
    await userEvent.click(within(card).getByRole("link", { name: "Confirm" }));

    expect(await screen.findByRole("heading", { name: "Confirm receipt #7" })).toBeInTheDocument();
  });

  it("starts from the Store proposed from the header, the receipt's date and its total", async () => {
    open({ headerStores: { 7: 2 } });

    expect(await screen.findByLabelText("Store")).toHaveValue("2");
    expect(screen.getByLabelText("Date")).toHaveValue("2026-12-05");
    expect(screen.getByLabelText("Total with taxes")).toHaveValue(8.21);
    expect(await line("NATRL 2% 2L")).toBeInTheDocument();
    expect(await line("BANANES")).toBeInTheDocument();
  });

  it("starts from the Store picked from GPS at upload when the header names none", async () => {
    open({ receipts: [{ ...readReceipt(), proposedStoreId: 1 }] });

    expect(await screen.findByLabelText("Store")).toHaveValue("1");
  });

  it("matches a line to an Item, skips the rest, takes an edited price and saves it all in one write", async () => {
    const api = open({ headerStores: { 7: 1 } });
    await screen.findByRole("option", { name: "Maxi Laurier" });

    const milkLine = await match("NATRL 2% 2L", "natrel", "Natrel 2% milk 2 L");
    const price = within(milkLine).getByLabelText("Price paid");
    expect(price).toHaveValue(4.99); // 5.49 less the 0.50 member price
    await userEvent.clear(price);
    await userEvent.type(price, "4.79");
    expect(within(await line("BANANES")).getByText("Skipped")).toBeInTheDocument();
    await confirm();

    expect(await screen.findByRole("heading", { name: "Trips" })).toBeInTheDocument();
    expect(api.confirmations).toEqual([
      { id: 7, body: { storeId: 1, date: "2026-12-05", total: 8.21, lines: [{ line: 0, itemId: 11, price: 4.79, basis: "Package" }] } },
    ]);
    const trip = within(await screen.findByRole("list", { name: "Trips" })).getByRole("listitem");
    expect(trip).toHaveTextContent("Maxi Laurier");
    expect(trip).toHaveTextContent("2026-12-05");
    expect(trip).toHaveTextContent("€8.21");
  });

  it("lets the user change the Store, the date and the total", async () => {
    const api = open({ headerStores: { 7: 1 } });
    await screen.findByRole("option", { name: "IGA Duchemin" });

    await userEvent.selectOptions(screen.getByLabelText("Store"), "IGA Duchemin");
    await userEvent.clear(screen.getByLabelText("Date"));
    await userEvent.type(screen.getByLabelText("Date"), "2026-12-04");
    await userEvent.clear(screen.getByLabelText("Total with taxes"));
    await userEvent.type(screen.getByLabelText("Total with taxes"), "9.50");
    await confirm();

    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body).toEqual({ storeId: 2, date: "2026-12-04", total: 9.5, lines: [] });
  });

  it("prices a weighed line per kg when the user says so", async () => {
    const api = open({ headerStores: { 7: 1 } });
    await screen.findByRole("option", { name: "Maxi Laurier" });

    const bananaLine = await match("BANANES", "banana", "Bananas");
    expect(within(bananaLine).getByLabelText("Price paid")).toHaveValue(1.74); // 2.15 for 1.234 kg
    await userEvent.selectOptions(within(bananaLine).getByLabelText("Per"), "kg");
    await confirm();

    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body.lines).toEqual([{ line: 1, itemId: 21, price: 1.74, basis: "Kg" }]);
  });

  it("prices a line with a fractional quantity per kg by default, as it was weighed", async () => {
    const api = open({ headerStores: { 7: 1 } });
    await screen.findByRole("option", { name: "Maxi Laurier" });

    const bananaLine = await match("BANANES", "banana", "Bananas");
    expect(within(bananaLine).getByLabelText("Per")).toHaveDisplayValue("kg");
    expect(within(await line("NATRL 2% 2L")).getByText(/4\.99 each/)).toBeInTheDocument();
    expect(within(bananaLine).queryByText(/each/)).not.toBeInTheDocument();
    await confirm();

    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body.lines).toEqual([{ line: 1, itemId: 21, price: 1.74, basis: "Kg" }]);
  });

  it("lets a matched line be skipped again", async () => {
    const api = open({ headerStores: { 7: 1 } });
    await screen.findByRole("option", { name: "Maxi Laurier" });

    const milkLine = await match("NATRL 2% 2L", "natrel", "Natrel 2% milk 2 L");
    await userEvent.click(within(milkLine).getByRole("button", { name: "Skip" }));
    expect(within(milkLine).getByText("Skipped")).toBeInTheDocument();
    await confirm();

    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body.lines).toEqual([]);
  });

  it("saves nothing until a Store is chosen when none is proposed", async () => {
    const api = open();
    expect(await screen.findByLabelText("Store")).toHaveValue("");

    await confirm();

    expect(await screen.findByRole("alert")).toHaveTextContent("Choose a Store.");
    expect(api.confirmations).toEqual([]);
  });

  it("saves nothing while a matched line has no price", async () => {
    const api = open({ headerStores: { 7: 1 } });
    await screen.findByRole("option", { name: "Maxi Laurier" });

    const milkLine = await match("NATRL 2% 2L", "natrel", "Natrel 2% milk 2 L");
    await userEvent.clear(within(milkLine).getByLabelText("Price paid"));
    await confirm();

    expect(await screen.findByRole("alert")).toHaveTextContent("Enter the price paid for NATRL 2% 2L.");
    expect(api.confirmations).toEqual([]);
  });

  it("shows the server's refusal and stays on the screen", async () => {
    open({ headerStores: { 7: 1 }, refuseConfirmations: { status: 409, detail: "This receipt is already confirmed." } });
    await screen.findByRole("option", { name: "Maxi Laurier" });

    await confirm();

    expect(await screen.findByRole("alert")).toHaveTextContent("This receipt is already confirmed.");
    expect(screen.getByRole("heading", { name: "Confirm receipt #7" })).toBeInTheDocument();
  });

  it("refreshes the offline copy once confirmed, so the new history reaches Verdicts with no signal", async () => {
    const cutOffs = [cutOffsFixture({ productId: 1, sightingCount: 3 })];
    open({ headerStores: { 7: 1 } }, { cutOffs });
    await waitFor(async () => expect((await savedOfflineCopy())?.cutOffs[0].sightingCount).toBe(3));
    await screen.findByRole("option", { name: "Maxi Laurier" });

    await match("NATRL 2% 2L", "natrel", "Natrel 2% milk 2 L");
    cutOffs[0] = cutOffsFixture({ productId: 1, sightingCount: 4 });
    await confirm();

    await waitFor(async () => expect((await savedOfflineCopy())?.cutOffs[0].sightingCount).toBe(4));
  });

  it("is done once: a confirmed receipt shows as confirmed, with nothing to confirm or delete", async () => {
    open({ receipts: [{ ...readReceipt(), status: "Confirmed" }] }, { route: "/receipts" });

    const card = await screen.findByRole("article", { name: "Receipt #7" });

    expect(within(card).getByText("Confirmed")).toBeInTheDocument();
    expect(within(card).queryByRole("link", { name: "Confirm" })).not.toBeInTheDocument();
    expect(within(card).queryByRole("button", { name: "Delete" })).not.toBeInTheDocument();
  });
});

describe("The add-up check on the confirm screen", () => {
  const result = (counted: number, printed: number) => ({ counted, printed, difference: counted - printed, matches: Math.abs(counted - printed) < 0.005 });

  it("warns when the lines don't come to the receipt's subtotal, and asks to check them against the photo", async () => {
    open({ addUps: { 7: { lines: result(45.91, 50.9), total: null, count: null, addsUp: false } } });

    expect(await screen.findByText("The lines come to $45.91 but the receipt's subtotal is $50.90.")).toBeInTheDocument();
    expect(screen.getByText("Check the lines against the photo.")).toBeInTheDocument();
    expect(screen.queryByText("Adds up to the receipt's subtotal")).not.toBeInTheDocument();
  });

  it("warns when the subtotal plus taxes doesn't make the total", async () => {
    open({ addUps: { 7: { lines: result(7.14, 7.14), total: result(8.21, 9.0), count: null, addsUp: false } } });

    expect(await screen.findByText("The subtotal plus taxes comes to $8.21 but the receipt's total is $9.00.")).toBeInTheDocument();
    expect(screen.queryByText(/The lines come to/)).not.toBeInTheDocument();
  });

  it("says both when both checks fail", async () => {
    open({ addUps: { 7: { lines: result(45.91, 50.9), total: result(8.21, 9.0), count: null, addsUp: false } } });

    expect(await screen.findByText(/The lines come to \$45.91/)).toBeInTheDocument();
    expect(screen.getByText(/The subtotal plus taxes comes to \$8.21/)).toBeInTheDocument();
  });

  it("warns when the articles read don't match the printed item count", async () => {
    open({ addUps: { 7: { lines: null, total: null, count: result(9, 10), addsUp: false } } });

    expect(await screen.findByText("10 articles printed, 9 read.")).toBeInTheDocument();
    expect(screen.getByText("Check the lines against the photo.")).toBeInTheDocument();
  });

  it("says 1 article in the singular", async () => {
    open({ addUps: { 7: { lines: null, total: null, count: result(2, 1), addsUp: false } } });

    expect(await screen.findByText("1 article printed, 2 read.")).toBeInTheDocument();
  });

  it("shows no count warning when the count matches", async () => {
    open({ addUps: { 7: { lines: result(7.14, 7.14), total: null, count: result(10, 10), addsUp: true } } });

    expect(await screen.findByText("Adds up to the receipt's subtotal")).toBeInTheDocument();
    expect(screen.queryByText(/articles? printed/)).not.toBeInTheDocument();
  });

  it("notes that it adds up when every check that could be made matches", async () => {
    open({ addUps: { 7: { lines: result(7.14, 7.14), total: null, count: null, addsUp: true } } });

    expect(await screen.findByText("Adds up to the receipt's subtotal")).toBeInTheDocument();
    expect(screen.queryByText(/Check the lines against the photo/)).not.toBeInTheDocument();
  });

  it("shows neither when nothing could be checked", async () => {
    open();

    await screen.findByRole("group", { name: "NATRL 2% 2L" });
    expect(screen.queryByText(/Adds up/)).not.toBeInTheDocument();
    expect(screen.queryByText(/Check the lines against the photo/)).not.toBeInTheDocument();
  });

  it("never blocks confirming", async () => {
    const api = open({ headerStores: { 7: 1 }, addUps: { 7: { lines: result(45.91, 50.9), total: null, count: null, addsUp: false } } });
    await screen.findByText(/The lines come to/);
    await screen.findByRole("option", { name: "Maxi Laurier" });

    await match("NATRL 2% 2L", "natrel", "Natrel 2% milk 2 L");
    await confirm();

    expect(await screen.findByRole("heading", { name: "Trips" })).toBeInTheDocument();
    expect(api.confirmations).toHaveLength(1);
  });
});

describe("Trips", () => {
  it("are listed with their Store, date and total, newest first", async () => {
    open(
      {
        trips: [
          tripFixture({ id: 1, storeName: "Maxi Laurier", date: "2026-11-20", total: 42.1, receiptId: 3 }),
          tripFixture({ id: 2, storeName: "IGA Duchemin", date: "2026-12-01", total: 12.5, receiptId: 4 }),
        ],
      },
      { route: "/trips" },
    );

    const trips = within(await screen.findByRole("list", { name: "Trips" })).getAllByRole("listitem");

    expect(trips.map((t) => t.textContent)).toEqual([
      expect.stringMatching(/IGA Duchemin.*2026-12-01.*€12\.50/),
      expect.stringMatching(/Maxi Laurier.*2026-11-20.*€42\.10/),
    ]);
  });

  it("say how to get one when there are none yet", async () => {
    open({}, { route: "/trips" });

    expect(await screen.findByText("No Trips yet. Confirm a read receipt to add one.")).toBeInTheDocument();
  });

  it("are reached from Home", async () => {
    open({}, { route: "/" });

    expect(await screen.findByRole("link", { name: "Trips" })).toHaveAttribute("href", "/trips");
  });
});
