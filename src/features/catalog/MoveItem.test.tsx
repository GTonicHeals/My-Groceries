import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { describe, expect, it } from "vitest";
import App from "../../App";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

const catalog = () => [
  productFixture({
    id: 1,
    name: "Bananas",
    measure: "Weight",
    items: [
      itemFixture({ id: 11, productId: 1, name: "Bunch of 6", brand: null, soldAs: "Count", packageSize: 6, conversion: 0.12 }),
      itemFixture({ id: 12, productId: 1, name: "Loose", brand: null, soldAs: "Weight", packageSize: 1 }),
    ],
  }),
  productFixture({ id: 2, name: "Plantains", measure: "Weight" }),
  productFixture({ id: 3, name: "Fruit juice", measure: "Volume" }),
];

async function openMove(name: string) {
  await screen.findByText(name);
  await userEvent.click(screen.getByRole("button", { name: `Move ${name}` }));
}

describe("Moving an Item to another Product", () => {
  it("finds the Product by search and moves the Item there without a warning when nothing is lost", async () => {
    const api = catalogApi(catalog());
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await openMove("Bunch of 6");

    await userEvent.type(screen.getByLabelText("Move to Product"), "plant");
    expect(screen.queryByRole("button", { name: "Move to Fruit juice" })).not.toBeInTheDocument();
    await userEvent.click(await screen.findByRole("button", { name: "Move to Plantains" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Moved Bunch of 6 to Plantains.");
    expect(api.requests.at(-1)).toEqual({ method: "POST", path: "/items/11/move", body: { productId: 2 } });
    expect(screen.queryByText("Bunch of 6", { selector: "span" })).not.toBeInTheDocument();
    expect(api.products[1].items.map((i) => [i.name, i.conversion])).toEqual([["Bunch of 6", 0.12]]);
  });

  it("does not offer the Item's own Product", async () => {
    server.use(...catalogApi(catalog()).handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await openMove("Loose");

    await screen.findByRole("button", { name: "Move to Plantains" });

    expect(screen.queryByRole("button", { name: "Move to Bananas" })).not.toBeInTheDocument();
  });

  it("warns before a move to another Measure clears the conversion, and moves only once confirmed", async () => {
    const api = catalogApi(catalog());
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await openMove("Bunch of 6");

    await userEvent.click(await screen.findByRole("button", { name: "Move to Fruit juice" }));

    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("Its conversion is counted in Weight, so it is cleared.");
    expect(dialog).toHaveTextContent("no Unit price until you add a conversion");
    expect(api.requests).toHaveLength(0);

    await userEvent.click(within(dialog).getByRole("button", { name: "Move" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Moved Bunch of 6 to Fruit juice.");
    expect(api.requests.at(-1)?.body).toEqual({ productId: 3 });
    expect(api.products[2].items[0].conversion).toBeNull();
  });

  it("leaves the Item where it is when the warning is cancelled", async () => {
    const api = catalogApi(catalog());
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await openMove("Loose");

    await userEvent.click(await screen.findByRole("button", { name: "Move to Fruit juice" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("no Unit price until you add a conversion");
    expect(dialog).not.toHaveTextContent("conversion is counted");
    await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));

    expect(api.requests).toHaveLength(0);
    expect(api.products[0].items).toHaveLength(2);
  });

  it("shows the server's reason when a move fails", async () => {
    const api = catalogApi(catalog());
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await openMove("Loose");
    server.use(
      http.post("/api/items/:id/move", () =>
        HttpResponse.json({ title: "Conflict", status: 409, detail: "Could not move." }, { status: 409 }),
      ),
    );

    await userEvent.click(await screen.findByRole("button", { name: "Move to Plantains" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Could not move.");
  });
});
