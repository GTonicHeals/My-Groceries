import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import App from "../../App";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { cutOffsFixture, cutOffsHandler } from "../../test/cutOffsApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingsApi, storeFixture } from "../../test/sightingsApi";

// The arithmetic is the server's (and the shared parity table's); these tests check what the phone shows for an
// Item sold differently from its Product: a Verdict through the conversion, or none and a way to add it.

function setUp(conversion: number | null) {
  const catalog = catalogApi([
    productFixture({
      id: 2,
      name: "Bananas",
      measure: "Weight",
      items: [itemFixture({ id: 21, productId: 2, name: "Bunch of 6", soldAs: "Count", packageSize: 6, conversion })],
    }),
  ]);
  const sightings = sightingsApi({ products: catalog.products, stores: [storeFixture({ id: 1, name: "Maxi Laurier" })] });
  server.use(...catalog.handlers, ...sightings.handlers, cutOffsHandler(cutOffsFixture()));
}

async function chooseTheBunch() {
  renderWithProviders(<App />, { route: "/record" });
  await userEvent.type(await screen.findByLabelText("Find an Item"), "bunch");
  await userEvent.click(await screen.findByRole("button", { name: /^Bunch of 6/ }));
  await userEvent.selectOptions(await screen.findByLabelText("Store"), "Maxi Laurier");
}

const enterPrice = (price: string) => userEvent.type(screen.getByLabelText("Price on the tag"), price);

describe("Record a price for an Item sold differently from its Product", () => {
  it("gives a Verdict from the Unit price through the conversion", async () => {
    setUp(0.12);
    await chooseTheBunch();

    await enterPrice("1.44"); // 1.44 / (6 each x 0.12 kg) = 2.00 / kg

    expect(await screen.findByRole("region", { name: "Verdict" })).toHaveTextContent("Unit price $2.00 / kg");
    expect(screen.queryByText(/Add its conversion/)).not.toBeInTheDocument();
  });

  it("shows no Verdict, and a link to add the conversion, when the Item has none", async () => {
    setUp(null);
    await chooseTheBunch();

    await enterPrice("1.44");

    expect(await screen.findByText(/No Verdict/)).toHaveTextContent("Bunch of 6 is sold by Count, not Weight");
    expect(screen.getByRole("link", { name: "Add its conversion" })).toHaveAttribute("href", "/products/2?edit=21");
    expect(screen.queryByRole("region", { name: "Verdict" })).not.toBeInTheDocument();
  });

  it("still offers a per-kg tag for an Item sold each, which needs no conversion", async () => {
    setUp(null);
    await chooseTheBunch();

    expect(within(screen.getByLabelText("Price per")).getByRole("option", { name: "kg" })).toBeInTheDocument();
  });

  it("gives a Verdict and no hint for a per-kg tag on an Item sold each with no conversion", async () => {
    setUp(null);
    await chooseTheBunch();

    await userEvent.selectOptions(screen.getByLabelText("Price per"), "kg");
    await enterPrice("2");

    expect(await screen.findByRole("region", { name: "Verdict" })).toHaveTextContent("Unit price $2.00 / kg");
    expect(screen.queryByText(/No Verdict/)).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Add its conversion" })).not.toBeInTheDocument();
  });
});
