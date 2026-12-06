import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { describe, expect, it, vi } from "vitest";
import App from "../../App";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

const milk = productFixture({
  id: 1,
  name: "2% milk",
  measure: "Volume",
  items: [
    itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", brand: "Natrel", packageSize: 2 }),
    itemFixture({ id: 12, productId: 1, name: "Lactantia 2% milk 1 L", brand: "Lactantia", packageSize: 1 }),
  ],
});
const bananas = productFixture({ id: 2, name: "Bananas", measure: "Weight", items: [] });

describe("Products screen", () => {
  it("is reached from the home screen", async () => {
    server.use(...catalogApi().handlers);
    renderWithProviders(<App />);

    await userEvent.click(screen.getByRole("link", { name: "Products" }));

    expect(await screen.findByRole("heading", { name: "Products" })).toBeInTheDocument();
  });

  it("invites the first Product when there are none", async () => {
    server.use(...catalogApi().handlers);
    renderWithProviders(<App />, { route: "/products" });

    expect(await screen.findByText("No Products yet. Add your first one above.")).toBeInTheDocument();
  });

  it("lists Products by name with their measure and Items", async () => {
    server.use(...catalogApi([milk, bananas]).handlers);
    renderWithProviders(<App />, { route: "/products" });

    const links = await screen.findAllByRole("link", { name: /milk|Bananas/ });

    expect(links.map((l) => l.textContent)).toEqual(["2% milk", "Bananas"]);
    expect(links[0]).toHaveAttribute("href", "/products/1");
    const row = screen.getByRole("link", { name: "2% milk" }).closest("li")!;
    expect(within(row).getByText("Volume")).toBeInTheDocument();
    expect(within(row).getByText(/Natrel 2% milk 2 L/)).toBeInTheDocument();
    expect(within(row).getByText(/Lactantia 2% milk 1 L/)).toBeInTheDocument();
  });

  it("lists names alphabetically whatever their case", async () => {
    const named = (id: number, name: string) => productFixture({ id, name, measure: "Weight" });
    server.use(...catalogApi([named(1, "butter"), named(2, "Zucchini"), named(3, "Apples")]).handlers);
    renderWithProviders(<App />, { route: "/products" });

    const links = await screen.findAllByRole("link", { name: /butter|Zucchini|Apples/ });

    expect(links.map((l) => l.textContent)).toEqual(["Apples", "butter", "Zucchini"]);
  });

  it("creates a Product with a Measure, then adds Items to it in natural units", async () => {
    const api = catalogApi();
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products" });
    await screen.findByText(/No Products yet/);

    await userEvent.type(screen.getByLabelText("Name"), "2% milk");
    await userEvent.selectOptions(screen.getByLabelText("Measure"), "Volume");
    await userEvent.click(screen.getByRole("button", { name: "Add product" }));

    expect(await screen.findByRole("heading", { name: "2% milk" })).toBeInTheDocument();
    expect(api.requests[0]).toEqual({ method: "POST", path: "/products", body: { name: "2% milk", measure: "Volume" } });

    await userEvent.type(screen.getByLabelText("Item name"), "Natrel 2% milk 2 L");
    await userEvent.type(screen.getByLabelText("Brand (optional)"), "Natrel");
    await userEvent.type(screen.getByLabelText("Package size"), "2");
    await userEvent.selectOptions(screen.getByLabelText("Unit"), "L");
    await userEvent.click(screen.getByRole("button", { name: "Add item" }));

    const item = (await screen.findByText("Natrel 2% milk 2 L")).closest("li")!;
    expect(item).toHaveTextContent("Natrel · 2 L");

    await userEvent.type(screen.getByLabelText("Item name"), "Natrel 2% milk 500 mL");
    await userEvent.type(screen.getByLabelText("Package size"), "500");
    await userEvent.selectOptions(screen.getByLabelText("Unit"), "mL");
    await userEvent.click(screen.getByRole("button", { name: "Add item" }));

    expect((await screen.findByText("Natrel 2% milk 500 mL")).closest("li")).toHaveTextContent("500 mL");
    expect(api.requests.map((r) => r.body)).toEqual([
      { name: "2% milk", measure: "Volume" },
      { name: "Natrel 2% milk 2 L", brand: "Natrel", soldAs: "Volume", packageSize: 2, conversion: null, barcode: null },
      { name: "Natrel 2% milk 500 mL", brand: null, soldAs: "Volume", packageSize: 0.5, conversion: null, barcode: null },
    ]);
  });

  it("finds Products by typing a Product name, an Item name or a brand", async () => {
    server.use(...catalogApi([milk, bananas]).handlers);
    renderWithProviders(<App />, { route: "/products" });
    await screen.findByRole("link", { name: "Bananas" });
    const search = screen.getByRole("searchbox", { name: "Search Products and Items" });

    await userEvent.type(search, "banan");
    expect(await screen.findByRole("link", { name: "Bananas" })).toBeInTheDocument();
    await waitForLinkGone("2% milk");

    await userEvent.clear(search);
    await userEvent.type(search, "lactantia");
    expect(await screen.findByRole("link", { name: "2% milk" })).toBeInTheDocument();
    await waitForLinkGone("Bananas");
  });

  it("says when nothing matches the search", async () => {
    server.use(...catalogApi([milk]).handlers);
    renderWithProviders(<App />, { route: "/products" });
    await screen.findByRole("link", { name: "2% milk" });

    await userEvent.type(screen.getByRole("searchbox", { name: "Search Products and Items" }), "zzz");

    expect(await screen.findByText("No Products or Items match “zzz”.")).toBeInTheDocument();
  });

  it("shows the reason when a Product cannot be added", async () => {
    server.use(
      http.post("/api/products", () =>
        HttpResponse.json({ title: "Bad Request", status: 400, detail: "Name is required." }, { status: 400 }),
      ),
      http.get("/api/products", () => HttpResponse.json([])),
    );
    renderWithProviders(<App />, { route: "/products" });
    await screen.findByText(/No Products yet/);

    await userEvent.click(screen.getByRole("button", { name: "Add product" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Name is required.");
  });
});

async function waitForLinkGone(name: string) {
  await vi.waitFor(() => expect(screen.queryByRole("link", { name })).not.toBeInTheDocument());
}
