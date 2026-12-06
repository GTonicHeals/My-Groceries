import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { describe, expect, it } from "vitest";
import App from "../../App";
import type { Settings } from "../../api/types";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { cutOffsFixture, cutOffsHandler } from "../../test/cutOffsApi";
import { settingsFixture } from "../../test/fixtures";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingFixture, sightingsApi, storeFixture } from "../../test/sightingsApi";

// The same Unit price (2.50 / L, stored per base unit) shown under each account setting. Fixture cut-offs:
// Best price 2, Deal below 2.7, per L; the Item is 2 L.

function setUp(settings: Partial<Settings>) {
  const catalog = catalogApi([
    productFixture({
      id: 1,
      name: "2% milk",
      measure: "Volume",
      items: [itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", packageSize: 2 })],
    }),
  ]);
  const api = sightingsApi({
    products: catalog.products,
    stores: [storeFixture({ id: 1, name: "Maxi Laurier" })],
    sightings: [sightingFixture({ id: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", itemId: 11, storeId: 1, price: 5 })],
  });
  server.use(
    ...catalog.handlers,
    ...api.handlers,
    cutOffsHandler(cutOffsFixture()),
    http.get("/api/settings", () => HttpResponse.json(settingsFixture(settings))),
  );
}

async function enterPriceOnTheRecordPage(price: string) {
  renderWithProviders(<App />, { route: "/record" });
  await userEvent.type(await screen.findByLabelText("Find an Item"), "milk");
  await userEvent.click(await screen.findByRole("button", { name: /^Natrel 2% milk 2 L/ }));
  await userEvent.selectOptions(await screen.findByLabelText("Store"), "Maxi Laurier");
  await userEvent.type(screen.getByLabelText("Price on the tag"), price);
  return screen.findByRole("region", { name: "Verdict" });
}

describe("Unit prices in the account's display units", () => {
  it("shows the Verdict per L in Metric", async () => {
    setUp({ currencySymbol: "$", displayUnits: "Metric" });

    const verdict = await enterPriceOnTheRecordPage("5.5"); // 2.75 / L

    expect(verdict).toHaveTextContent("Unit price $2.75 / L");
    expect(verdict).toHaveTextContent("Cheapest seen: $2.00 / L at IGA on 2026-11-20");
  });

  it("shows the same Verdict per gal, with the account's symbol, in US", async () => {
    setUp({ currencySymbol: "€", displayUnits: "US" });

    const verdict = await enterPriceOnTheRecordPage("5.5"); // 2.75 / L = 10.4099 / gal

    expect(verdict).toHaveTextContent("Unit price €10.4099 / gal");
    expect(verdict).toHaveTextContent("Cheapest seen: €7.5708 / gal at IGA on 2026-11-20");
    expect(verdict).not.toHaveTextContent("/ L");
  });

  it("still compares in base units, so the Verdict does not depend on the display units", async () => {
    setUp({ displayUnits: "US" });

    const verdict = await enterPriceOnTheRecordPage("5.4"); // exactly on the Deal threshold, 2.70 / L

    expect(verdict).toHaveTextContent("Deal");
  });

  it.each([
    ["5", "2 for €5"],
    ["2.5", "2 for €2.5"],
  ])("words a MultiBuy's default Condition at %s exactly as the server stores it", async (total, wording) => {
    setUp({ currencySymbol: "€" });
    await enterPriceOnTheRecordPage(total);

    await userEvent.click(screen.getByLabelText("Special"));
    await userEvent.selectOptions(screen.getByLabelText("Condition"), "MultiBuy");
    await userEvent.type(screen.getByLabelText("Quantity to buy"), "2");

    expect(await screen.findByRole("region", { name: "Verdict" })).toHaveTextContent(`Condition: ${wording}`);
    expect(screen.getByLabelText("Condition wording")).toHaveAttribute("placeholder", "Leave blank for “2 for €5”");
  });

  it("shows the Unit price in the price history in Metric", async () => {
    setUp({ currencySymbol: "£", displayUnits: "Metric" });
    renderWithProviders(<App />, { route: "/products/1" });

    const history = await screen.findByRole("list", { name: "Price history" });

    expect(history).toHaveTextContent("£5.00");
    expect(history).toHaveTextContent("£2.50 / L");
  });

  it("shows the same Unit price in the price history per gal in US", async () => {
    setUp({ currencySymbol: "£", displayUnits: "US" });
    renderWithProviders(<App />, { route: "/products/1" });

    const history = await screen.findByRole("list", { name: "Price history" });

    expect(history).toHaveTextContent("£5.00"); // the price as entered is not converted
    expect(history).toHaveTextContent("£9.4635 / gal");
  });
});
