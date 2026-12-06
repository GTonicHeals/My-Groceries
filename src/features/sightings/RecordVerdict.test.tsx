import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import App from "../../App";
import type { CutOffs } from "../../api/types";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { cutOffsFixture, cutOffsHandler } from "../../test/cutOffsApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingsApi, storeFixture } from "../../test/sightingsApi";

// The rule is the server's and is tested at the API. These tests only check that the phone compares and
// displays according to the cut-offs it is given. The fixture cut-offs: Best price 2, Deal below 2.7,
// plausible 1 to 9, per L; the Item is 2 L, so a tag price of 4 is 2.00 / L.

function setUp(cutOffs: Partial<CutOffs> = {}) {
  const catalog = catalogApi([
    productFixture({
      id: 1,
      name: "2% milk",
      measure: "Volume",
      items: [itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", packageSize: 2 })],
    }),
  ]);
  const sightings = sightingsApi({ products: catalog.products, stores: [storeFixture({ id: 1, name: "Maxi Laurier" })] });
  server.use(...catalog.handlers, ...sightings.handlers, cutOffsHandler(cutOffsFixture(cutOffs)));
  return sightings;
}

async function startOnTheRecordPage() {
  renderWithProviders(<App />, { route: "/record" });
  await userEvent.type(await screen.findByLabelText("Find an Item"), "milk");
  await userEvent.click(await screen.findByRole("button", { name: /^Natrel 2% milk 2 L/ }));
  await userEvent.selectOptions(await screen.findByLabelText("Store"), "Maxi Laurier");
}

const enterPrice = (price: string) => userEvent.type(screen.getByLabelText("Price on the tag"), price);
const verdict = () => screen.findByRole("region", { name: "Verdict" });

describe("Verdict at the shelf", () => {
  it("says Best price at or below the best price, and where and at what Unit price it was cheapest", async () => {
    const api = setUp();
    await startOnTheRecordPage();

    await enterPrice("4");

    const shown = await verdict();
    expect(shown).toHaveTextContent("Best price");
    expect(shown).toHaveTextContent("$2.00 / L");
    expect(shown).toHaveTextContent("Cheapest seen: $2.00 / L at IGA on 2026-11-20");
    expect(api.requests).toEqual([]); // before saving
  });

  it("says Deal above the best price and at or below the Deal threshold", async () => {
    setUp();
    await startOnTheRecordPage();

    await enterPrice("5.4"); // 2.70 / L, exactly on the threshold

    expect(within(await verdict()).getByText("Deal")).toBeInTheDocument();
  });

  it("says Not a deal above the Deal threshold", async () => {
    setUp();
    await startOnTheRecordPage();

    await enterPrice("5.5"); // 2.75 / L

    expect(await verdict()).toHaveTextContent("Not a deal");
  });

  it("says Not enough history, and still shows what it has seen, when the server says so", async () => {
    setUp({ status: "NotEnoughHistory", sightingCount: 2 });
    await startOnTheRecordPage();

    await enterPrice("4");

    const shown = await verdict();
    expect(shown).toHaveTextContent("Not enough history");
    expect(shown).toHaveTextContent("Cheapest seen: $2.00 / L at IGA");
  });

  it("follows whatever cut-offs the server gives", async () => {
    setUp({ bestPriceAtOrBelow: 3, dealBelow: 4, bestPriceSeenAt: { storeName: "Super C", date: "2026-10-01" } });
    await startOnTheRecordPage();

    await enterPrice("5.5"); // 2.75 / L

    const shown = await verdict();
    expect(shown).toHaveTextContent("Best price");
    expect(shown).toHaveTextContent("Cheapest seen: $3.00 / L at Super C on 2026-10-01");
  });

  it("shows nothing until a valid price is entered", async () => {
    setUp();
    await startOnTheRecordPage();
    expect(screen.queryByRole("region", { name: "Verdict" })).not.toBeInTheDocument();

    await enterPrice("0");
    expect(screen.queryByRole("region", { name: "Verdict" })).not.toBeInTheDocument();

    await userEvent.clear(screen.getByLabelText("Price on the tag"));
    await enterPrice("4");
    expect(await verdict()).toBeInTheDocument();
  });

  it("does not count the price being entered in its own Verdict: the Verdict follows the server's cut-offs only", async () => {
    setUp({ bestPriceAtOrBelow: 2, dealBelow: 2 });
    await startOnTheRecordPage();

    await enterPrice("3"); // 1.50 / L, below the saved best price

    expect(await verdict()).toHaveTextContent("Best price");
    await userEvent.clear(screen.getByLabelText("Price on the tag"));
    await enterPrice("4.2"); // 2.10 / L: just above it, and the earlier entry left no trace
    expect(await screen.findByText("Not a deal")).toBeInTheDocument();
  });
});

describe("Are you sure?", () => {
  it.each([
    ["more than three times", "20"], // 10.00 / L, above 9
    ["less than a third of", "1.5"], // 0.75 / L, below 1
  ])("asks before saving a price %s the Typical price, and saves only once confirmed", async (_, price) => {
    const api = setUp();
    await startOnTheRecordPage();
    await enterPrice(price);

    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    const dialog = await screen.findByRole("alertdialog", { name: "Are you sure?" });
    expect(api.requests).toEqual([]);
    await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));
    expect(api.requests).toEqual([]);

    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    await userEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Save anyway" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Saved Natrel 2% milk 2 L");
    expect(api.requests).toHaveLength(1);
    expect(api.requests[0].body).toMatchObject({ price: Number(price) });
  });

  it("saves a price inside the plausible range without asking", async () => {
    const api = setUp();
    await startOnTheRecordPage();
    await enterPrice("18"); // 9.00 / L, on the edge

    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("status")).toBeInTheDocument();
    expect(api.requests).toHaveLength(1);
  });

  it("does not ask without enough history", async () => {
    const api = setUp({ status: "NotEnoughHistory", sightingCount: 1 });
    await startOnTheRecordPage();
    await enterPrice("500");

    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("status")).toBeInTheDocument();
    expect(api.requests).toHaveLength(1);
  });
});
