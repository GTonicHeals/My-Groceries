import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { describe, expect, it, vi } from "vitest";
import App from "../../App";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingsApi, storeFixture } from "../../test/sightingsApi";

const milk = () =>
  productFixture({
    id: 1,
    name: "2% milk",
    measure: "Volume",
    items: [itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", brand: "Natrel", packageSize: 2 })],
  });

function setUp() {
  const catalog = catalogApi([milk()]);
  const sightings = sightingsApi({
    products: catalog.products,
    stores: [storeFixture({ id: 1, name: "Maxi Laurier" }), storeFixture({ id: 2, name: "IGA" })],
  });
  server.use(...catalog.handlers, ...sightings.handlers);
  return sightings;
}

const localToday = () => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
};

async function pickItem() {
  await userEvent.type(screen.getByLabelText("Find an Item"), "milk");
  await userEvent.click(await screen.findByRole("button", { name: /^Natrel 2% milk 2 L/ }));
}

describe("Record a price", () => {
  it("is reachable from home", async () => {
    setUp();
    renderWithProviders(<App />);

    await userEvent.click(await screen.findByRole("link", { name: "Record a price" }));

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
  });

  it("finds an Item by name, takes a Store from the list and saves a Sighting with its Unit price", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });

    await pickItem();
    await userEvent.selectOptions(await screen.findByLabelText("Store"), "IGA");
    await userEvent.type(screen.getByLabelText("Price on the tag"), "5");
    await userEvent.click(screen.getByLabelText("Special"));
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Saved Natrel 2% milk 2 L at IGA: $5.00 ($2.50 / L)");
    expect(api.requests).toHaveLength(1);
    expect(api.requests[0]).toMatchObject({
      method: "POST",
      path: "/sightings",
      body: { itemId: 11, storeId: 2, date: localToday(), price: 5, isSpecial: true },
    });
    expect((api.requests[0].body as { id: string }).id).toMatch(/^[0-9a-f-]{36}$/);
  });

  it("saves a price for the date entered", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });

    await pickItem();
    await userEvent.selectOptions(await screen.findByLabelText("Store"), "Maxi Laurier");
    await userEvent.type(screen.getByLabelText("Price on the tag"), "4.99");
    await userEvent.clear(screen.getByLabelText("Date"));
    await userEvent.type(screen.getByLabelText("Date"), "2026-11-20");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    await screen.findByRole("status");
    expect(api.requests[0].body).toMatchObject({ date: "2026-11-20", price: 4.99, isSpecial: false });
  });

  it("adds a new Store by name and uses it", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });

    await pickItem();
    await userEvent.type(await screen.findByLabelText("New Store name"), "Super C");
    await userEvent.click(screen.getByRole("button", { name: "Add Store" }));
    expect(await screen.findByRole("option", { name: "Super C" })).toBeInTheDocument();
    expect(screen.getByLabelText("Store")).toHaveDisplayValue("Super C");
    await userEvent.type(screen.getByLabelText("Price on the tag"), "3");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    await screen.findByRole("status");
    expect(api.requests.map((r) => [r.method, r.path])).toEqual([
      ["POST", "/stores"],
      ["POST", "/sightings"],
    ]);
    expect(api.requests[0].body).toEqual({ name: "Super C" });
    expect(api.requests[1].body).toMatchObject({ storeId: 500 });
  });

  it("asks for what is missing", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });
    await screen.findByLabelText("Find an Item");

    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Find and choose an Item.");

    await pickItem();
    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Choose a Store.");

    await userEvent.selectOptions(screen.getByLabelText("Store"), "IGA");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Enter a price above zero.");
    expect(api.requests).toEqual([]);
  });

  it("retries a failed save under the same id, so it cannot be saved twice", async () => {
    vi.spyOn(console, "error").mockImplementation(() => {});
    const api = setUp();
    const failed: { id: string }[] = [];
    server.use(
      http.post(
        "/api/sightings",
        async ({ request }) => {
          failed.push((await request.clone().json()) as { id: string });
          return new HttpResponse(null, { status: 500 });
        },
        { once: true },
      ),
    );
    renderWithProviders(<App />, { route: "/record" });
    await pickItem();
    await userEvent.selectOptions(await screen.findByLabelText("Store"), "IGA");
    await userEvent.type(screen.getByLabelText("Price on the tag"), "5");

    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Something went wrong. Please try again.");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    await screen.findByRole("status");

    expect(failed).toHaveLength(1);
    expect(api.requests).toHaveLength(1);
    expect((api.requests[0].body as { id: string }).id).toBe(failed[0].id);
  });

  it("is ready for the next price after saving, with a new id and the same Store", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem();
    await userEvent.selectOptions(await screen.findByLabelText("Store"), "IGA");
    await userEvent.type(screen.getByLabelText("Price on the tag"), "5");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    await screen.findByRole("status");

    expect(screen.getByLabelText("Price on the tag")).toHaveValue(null);
    expect(screen.getByLabelText("Store")).toHaveDisplayValue("IGA");
    await pickItem();
    await userEvent.type(screen.getByLabelText("Price on the tag"), "6");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    await waitFor(() => expect(api.sightings).toHaveLength(2));
    const [first, second] = api.requests.map((r) => (r.body as { id: string }).id);
    expect(second).not.toBe(first);
  });
});
