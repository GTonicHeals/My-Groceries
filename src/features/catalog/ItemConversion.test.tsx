import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import App from "../../App";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

const bananas = () =>
  productFixture({
    id: 1,
    name: "Bananas",
    measure: "Weight",
    items: [
      itemFixture({ id: 11, productId: 1, name: "Bunch of 6", brand: null, soldAs: "Count", packageSize: 6, conversion: 0.12 }),
      itemFixture({ id: 12, productId: 1, name: "Loose", brand: null, soldAs: "Weight", packageSize: 1, conversion: null }),
    ],
  });

const rowOf = (name: string) => screen.getByText(name).closest("li")!;

describe("Items sold differently from their Product", () => {
  it("shows how an Item is sold and its conversion in natural units", async () => {
    server.use(...catalogApi([bananas()]).handlers);
    renderWithProviders(<App />, { route: "/products/1" });

    await screen.findByText("Bunch of 6");

    expect(rowOf("Bunch of 6")).toHaveTextContent("6 each · 1 each ≈ 120 g");
    expect(rowOf("Loose")).toHaveTextContent("1 kg");
    expect(rowOf("Loose")).not.toHaveTextContent("≈");
  });

  it("adds an Item sold each with its conversion typed as 1 each ≈ 120 g", async () => {
    const api = catalogApi([productFixture({ id: 1, name: "Bananas", measure: "Weight" })]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    const form = await screen.findByRole("form", { name: "New item" });
    expect(within(form).queryByLabelText(/^1 each/)).not.toBeInTheDocument(); // sold as its Product: no conversion

    await userEvent.type(within(form).getByLabelText("Item name"), "Bunch of 6");
    await userEvent.selectOptions(within(form).getByLabelText("Sold by"), "Count");
    await userEvent.type(within(form).getByLabelText("Package size"), "6");
    await userEvent.type(within(form).getByLabelText("1 each ≈"), "120");
    await userEvent.selectOptions(within(form).getByLabelText("Conversion unit"), "g");
    await userEvent.click(within(form).getByRole("button", { name: "Add item" }));

    expect(await screen.findByText("Bunch of 6")).toBeInTheDocument();
    expect(api.requests.at(-1)?.body).toEqual({ name: "Bunch of 6", brand: null, soldAs: "Count", packageSize: 6, conversion: 0.12, barcode: null });
  });

  it("adds a conversion later by editing the Item", async () => {
    const api = catalogApi([bananas()]);
    api.products[0].items[0].conversion = null;
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByText("Bunch of 6");
    expect(rowOf("Bunch of 6")).toHaveTextContent("needs a conversion");

    await userEvent.click(screen.getByRole("button", { name: "Edit Bunch of 6" }));
    const form = screen.getByRole("form", { name: "Edit item" });
    await userEvent.type(within(form).getByLabelText("1 each ≈"), "0.12");
    await userEvent.selectOptions(within(form).getByLabelText("Conversion unit"), "kg");
    await userEvent.click(within(form).getByRole("button", { name: "Save" }));

    await screen.findByText(/1 each ≈ 120 g/);
    expect(api.requests.at(-1)?.body).toEqual({ name: "Bunch of 6", brand: null, soldAs: "Count", packageSize: 6, conversion: 0.12, barcode: null });
  });

  it("opens the Item's edit form from the link on the phone (?edit=)", async () => {
    server.use(...catalogApi([bananas()]).handlers);
    renderWithProviders(<App />, { route: "/products/1?edit=11" });

    const form = await screen.findByRole("form", { name: "Edit item" });

    expect(within(form).getByLabelText("Item name")).toHaveValue("Bunch of 6");
    expect(within(form).getByLabelText("1 each ≈")).toHaveValue(120);
  });

  it("saves an Item opened and left alone exactly as it was stored", async () => {
    const api = catalogApi([
      productFixture({
        id: 1,
        name: "Bananas",
        measure: "Weight",
        items: [
          itemFixture({ id: 11, productId: 1, name: "Bunch", brand: null, soldAs: "Count", packageSize: 6, conversion: 0.1234567 }),
          itemFixture({ id: 12, productId: 1, name: "Bag 2.5 lb", brand: null, soldAs: "Weight", packageSize: 1.133981, conversion: null }),
        ],
      }),
    ]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByText("Bunch");

    for (const name of ["Bunch", "Bag 2.5 lb"]) {
      await userEvent.click(screen.getByRole("button", { name: `Edit ${name}` }));
      await userEvent.click(within(screen.getByRole("form", { name: "Edit item" })).getByRole("button", { name: "Save" }));
      await screen.findByRole("button", { name: `Edit ${name}` });
    }

    expect(api.requests.map((r) => r.body)).toEqual([
      { name: "Bunch", brand: null, soldAs: "Count", packageSize: 6, conversion: 0.1234567, barcode: null },
      { name: "Bag 2.5 lb", brand: null, soldAs: "Weight", packageSize: 1.133981, conversion: null, barcode: null },
    ]);
  });

  it("drops the conversion when the Item is sold as its Product again", async () => {
    const api = catalogApi([bananas()]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1?edit=11" });
    const form = await screen.findByRole("form", { name: "Edit item" });

    await userEvent.selectOptions(within(form).getByLabelText("Sold by"), "Weight");
    await userEvent.clear(within(form).getByLabelText("Package size"));
    await userEvent.type(within(form).getByLabelText("Package size"), "0.7");
    await userEvent.selectOptions(within(form).getByLabelText("Unit"), "kg");
    await userEvent.click(within(form).getByRole("button", { name: "Save" }));

    await screen.findByRole("button", { name: "Edit Bunch of 6" });
    expect(api.requests.at(-1)?.body).toEqual({ name: "Bunch of 6", brand: null, soldAs: "Weight", packageSize: 0.7, conversion: null, barcode: null });
  });

  it("clears the conversion when Sold by changes, so the old one is never sent for the new Measure", async () => {
    const api = catalogApi([bananas()]);
    api.products[0].items[0].conversion = 1.5;
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1?edit=11" });
    const form = await screen.findByRole("form", { name: "Edit item" });
    expect(within(form).getByLabelText("1 each ≈")).toHaveValue(1.5);
    expect(within(form).getByLabelText("Conversion unit")).toHaveValue("kg");

    await userEvent.selectOptions(within(form).getByLabelText("Sold by"), "Volume");

    expect(within(form).getByLabelText("1 L ≈")).toHaveValue(null);
    expect(within(form).getByLabelText("Conversion unit")).toHaveValue("g");
    await userEvent.type(within(form).getByLabelText("Package size"), "1");
    await userEvent.click(within(form).getByRole("button", { name: "Save" }));
    await screen.findByRole("button", { name: "Edit Bunch of 6" });
    expect(api.requests.at(-1)?.body).toMatchObject({ soldAs: "Volume", conversion: null });
  });

  it("refuses a conversion of zero", async () => {
    server.use(...catalogApi([bananas()]).handlers);
    renderWithProviders(<App />, { route: "/products/1?edit=11" });
    const form = await screen.findByRole("form", { name: "Edit item" });

    await userEvent.clear(within(form).getByLabelText("1 each ≈"));
    await userEvent.type(within(form).getByLabelText("1 each ≈"), "0");
    await userEvent.click(within(form).getByRole("button", { name: "Save" }));

    expect(await within(form).findByRole("alert")).toHaveTextContent("A conversion must be more than zero.");
  });
});
