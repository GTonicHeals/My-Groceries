import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import App from "../../App";
import { itemFixture, productFixture } from "../../test/catalogApi";
import { fakeGeolocation } from "../../test/fakeGeolocation";
import { accountApi, maxi, milk } from "../../test/offline";
import { parsedReceiptFixture, receiptFixture, receiptsApi, type RememberedName } from "../../test/receiptsApi";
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

/** Receipt #7 at Maxi Laurier, whose Chain remembers "NATRL 2% 2L" as the Natrel milk (Item 11). */
function open({ remembered = { 1: { "NATRL 2% 2L": 11 } } }: { remembered?: Record<number, Record<string, RememberedName>> } = {}) {
  accountApi("sam", { products: [milk(), bananas()], stores: [maxi(), iga()] });
  const api = receiptsApi({
    receipts: [receiptFixture({ id: 7, status: "Read", parsed: parsedReceiptFixture() })],
    stores: [maxi(), iga()],
    headerStores: { 7: 1 },
    receiptNames: remembered,
  });
  server.use(...api.handlers);
  renderWithProviders(<App />, { route: "/receipts/7/confirm", geolocator: fakeGeolocation({ failWith: "denied" }).geolocator });
  return api;
}

const line = (text: string) => screen.findByRole("group", { name: text });
const confirm = () => userEvent.click(screen.getByRole("button", { name: "Confirm receipt" }));

describe("Auto-matched receipt lines", () => {
  it("shows a line matched by its remembered Receipt name as matched automatically, and saves it as is", async () => {
    const api = open();

    const milkLine = await line("NATRL 2% 2L");
    expect(await within(milkLine).findByText("Natrel 2% milk 2 L")).toBeInTheDocument();
    expect(within(milkLine).getByText("Matched automatically")).toBeInTheDocument();
    expect(await within(milkLine).findByLabelText("Price paid")).toHaveValue(4.99);
    expect(within(await line("BANANES")).getByText("Skipped")).toBeInTheDocument();
    await confirm();

    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body.lines).toEqual([{ line: 0, itemId: 11, price: 4.99, basis: "Package" }]);
  });

  it("proposes the basis the Receipt name was last confirmed per", async () => {
    const api = open({ remembered: { 1: { "NATRL 2% 2L": 11, BANANES: { itemId: 21, basis: "Kg" } } } });

    const bananaLine = await line("BANANES");
    expect(await within(bananaLine).findByText("Matched automatically")).toBeInTheDocument();
    expect(within(bananaLine).getByLabelText("Per")).toHaveDisplayValue("kg");
    await confirm();

    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body.lines).toEqual([
      { line: 0, itemId: 11, price: 4.99, basis: "Package" },
      { line: 1, itemId: 21, price: 1.74, basis: "Kg" },
    ]);
  });

  it("lets the user skip an auto-matched line", async () => {
    const api = open();
    const milkLine = await line("NATRL 2% 2L");

    await userEvent.click(await within(milkLine).findByRole("button", { name: "Skip" }));

    expect(within(milkLine).getByText("Skipped")).toBeInTheDocument();
    expect(within(milkLine).queryByText("Matched automatically")).not.toBeInTheDocument();
    await confirm();
    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body.lines).toEqual([]);
  });

  it("lets the user change an auto-matched line to another Item", async () => {
    const api = open();
    const milkLine = await line("NATRL 2% 2L");
    await userEvent.click(await within(milkLine).findByRole("button", { name: "Skip" }));

    await userEvent.type(within(milkLine).getByLabelText("Find an Item"), "banana");
    await userEvent.click(await within(milkLine).findByRole("button", { name: /Bananas/ }));

    expect(within(milkLine).queryByText("Matched automatically")).not.toBeInTheDocument();
    await confirm();
    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body.lines).toEqual([{ line: 0, itemId: 21, price: 4.99, basis: "Package" }]);
  });

  it("keeps the line's match when only its price is edited", async () => {
    const api = open();
    const price = await within(await line("NATRL 2% 2L")).findByLabelText("Price paid");

    await userEvent.clear(price);
    await userEvent.type(price, "4.49");
    await confirm();

    await screen.findByRole("heading", { name: "Trips" });
    expect(api.confirmations[0].body.lines).toEqual([{ line: 0, itemId: 11, price: 4.49, basis: "Package" }]);
  });

  it("matches again for the Store the user changes to, and leaves lines they touched alone", async () => {
    open({ remembered: { 1: { "NATRL 2% 2L": 11 }, 2: { BANANES: 21 } } });
    await screen.findByRole("option", { name: "IGA Duchemin" });
    expect(within(await line("BANANES")).getByText("Skipped")).toBeInTheDocument();

    await userEvent.selectOptions(screen.getByLabelText("Store"), "IGA Duchemin");

    expect(await within(await line("BANANES")).findByText("Matched automatically")).toBeInTheDocument();
    expect(within(await line("NATRL 2% 2L")).getByText("Skipped")).toBeInTheDocument();
  });
});
