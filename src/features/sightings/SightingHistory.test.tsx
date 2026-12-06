import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import App from "../../App";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingFixture, sightingsApi, storeFixture } from "../../test/sightingsApi";

const milk = () =>
  productFixture({
    id: 1,
    name: "2% milk",
    measure: "Volume",
    items: [
      itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", packageSize: 2 }),
      itemFixture({ id: 12, productId: 1, name: "Lactantia 2% milk 4 L", packageSize: 4 }),
    ],
  });

const stores = () => [storeFixture({ id: 1, name: "Maxi Laurier" }), storeFixture({ id: 2, name: "IGA" })];

function setUp(sightings = [
  sightingFixture({ id: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", itemId: 11, storeId: 1, date: "2026-11-01", price: 5 }),
  sightingFixture({ id: "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb", itemId: 12, storeId: 2, date: "2026-12-03", price: 7, isSpecial: true }),
]) {
  const catalog = catalogApi([milk()]);
  const api = sightingsApi({ products: catalog.products, stores: stores(), sightings });
  server.use(...catalog.handlers, ...api.handlers);
  return { catalog, api };
}

// A row of the price history (the Product page also lists its Items by the same names).
const rowOf = (text: string) =>
  within(screen.getByRole("list", { name: "Price history" })).getByText(text, { exact: false }).closest("li")!;

describe("Product price history", () => {
  it("lists each Sighting newest first with its Item, Store, date, entered price, Special flag and Unit price", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/products/1" });

    const history = await screen.findByRole("list", { name: "Price history" });
    const rows = within(history).getAllByRole("listitem");

    expect(rows).toHaveLength(2);
    expect(rows[0]).toHaveTextContent("Lactantia 2% milk 4 L");
    expect(rows[0]).toHaveTextContent("IGA");
    expect(rows[0]).toHaveTextContent("2026-12-03");
    expect(rows[0]).toHaveTextContent("$7.00");
    expect(rows[0]).toHaveTextContent("Special");
    expect(rows[0]).toHaveTextContent("$1.75 / L");
    expect(rows[1]).toHaveTextContent("Natrel 2% milk 2 L");
    expect(rows[1]).toHaveTextContent("Maxi Laurier");
    expect(rows[1]).toHaveTextContent("2026-11-01");
    expect(rows[1]).toHaveTextContent("$5.00");
    expect(rows[1]).not.toHaveTextContent("Special");
    expect(rows[1]).toHaveTextContent("$2.50 / L");
  });

  it("says so when there are no Sightings yet", async () => {
    setUp([]);
    renderWithProviders(<App />, { route: "/products/1" });

    expect(await screen.findByText("No prices recorded yet.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Record a price" })).toHaveAttribute("href", "/record");
  });

  it("edits a Sighting and the Unit price follows", async () => {
    const { api } = setUp();
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("list", { name: "Price history" });

    await userEvent.click(within(rowOf("Natrel 2% milk 2 L")).getByRole("button", { name: "Edit" }));
    const form = screen.getByRole("form", { name: "Edit price" });
    const price = within(form).getByLabelText("Price on the tag");
    await userEvent.clear(price);
    await userEvent.type(price, "3");
    await userEvent.selectOptions(within(form).getByLabelText("Store"), "IGA");
    await userEvent.click(within(form).getByLabelText("Special"));
    await userEvent.click(within(form).getByRole("button", { name: "Save" }));

    const row = await screen.findByText("$1.50 / L");
    expect(row.closest("li")).toHaveTextContent("IGA");
    expect(row.closest("li")).toHaveTextContent("Special");
    expect(api.requests).toEqual([
      {
        method: "PUT",
        path: "/sightings/aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
        body: { itemId: 11, storeId: 2, date: "2026-11-01", price: 3, basis: "Package", isSpecial: true, condition: null, claimedRegularPrice: null },
      },
    ]);
  });

  it("can change which Item of the Product a Sighting is for", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("list", { name: "Price history" });

    await userEvent.click(within(rowOf("Natrel 2% milk 2 L")).getByRole("button", { name: "Edit" }));
    await userEvent.selectOptions(screen.getByLabelText("Item"), "Lactantia 2% milk 4 L");
    await userEvent.click(within(screen.getByRole("form", { name: "Edit price" })).getByRole("button", { name: "Save" }));

    expect(await screen.findByText("$1.25 / L")).toBeInTheDocument();
  });

  it("shows a new Unit price when the Item's size is edited", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("list", { name: "Price history" });
    expect(rowOf("Natrel 2% milk 2 L")).toHaveTextContent("$2.50 / L");

    await userEvent.click(screen.getByRole("button", { name: "Edit Natrel 2% milk 2 L" }));
    const form = screen.getByRole("form", { name: "Edit item" });
    await userEvent.clear(within(form).getByLabelText("Package size"));
    await userEvent.type(within(form).getByLabelText("Package size"), "4");
    await userEvent.click(within(form).getByRole("button", { name: "Save" }));

    await waitFor(() => expect(rowOf("Natrel 2% milk 2 L")).toHaveTextContent("$1.25 / L"));
  });

  it("deletes a Sighting after confirming", async () => {
    const { api } = setUp();
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("list", { name: "Price history" });

    await userEvent.click(within(rowOf("Natrel 2% milk 2 L")).getByRole("button", { name: "Delete" }));
    await userEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Delete" }));

    await waitFor(() => expect(within(screen.getByRole("list", { name: "Price history" })).getAllByRole("listitem")).toHaveLength(1));
    expect(api.requests).toEqual([{ method: "DELETE", path: "/sightings/aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", body: undefined }]);
    expect(screen.getByRole("list", { name: "Price history" })).not.toHaveTextContent("Maxi Laurier");
  });

  it("keeps a Sighting when the delete is cancelled", async () => {
    const { api } = setUp();
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("list", { name: "Price history" });

    await userEvent.click(within(rowOf("Natrel 2% milk 2 L")).getByRole("button", { name: "Delete" }));
    await userEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Cancel" }));

    expect(api.requests).toEqual([]);
    expect(rowOf("Natrel 2% milk 2 L")).toBeInTheDocument();
  });
});
