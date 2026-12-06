import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import App from "../../App";
import { barcodeLookupApi, suggestionFixture } from "../../test/barcodeLookupApi";
import { catalogApi, productFixture } from "../../test/catalogApi";
import { fakeScanner } from "../../test/fakeScanner";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingsApi, storeFixture } from "../../test/sightingsApi";

const BARCODE = "8076800195057";

/** Scans an unknown barcode and picks the Product, arriving at the new-Item form (or its lookup wait). */
async function scanAndChoose(productName: string) {
  const camera = fakeScanner();
  renderWithProviders(<App />, { route: "/scan", scanner: camera.scanner });
  await waitFor(() => expect(camera.running).toBe(true));
  camera.emit(BARCODE);
  await userEvent.click(await screen.findByRole("button", { name: productName }));
}

function setUp(lookup: ReturnType<typeof barcodeLookupApi>) {
  const catalog = catalogApi([
    productFixture({ id: 1, name: "Pasta", measure: "Weight" }),
    productFixture({ id: 2, name: "Milk", measure: "Volume" }),
  ]);
  const sightings = sightingsApi({ products: catalog.products, stores: [storeFixture({ id: 1, name: "IGA" })] });
  server.use(...catalog.handlers, ...sightings.handlers, ...lookup.handlers);
  return catalog;
}

describe("Suggestions for an unknown barcode", () => {
  it("prefill the new Item's name, brand and size, and stay editable", async () => {
    const lookup = barcodeLookupApi({ [BARCODE]: suggestionFixture() });
    const catalog = setUp(lookup);

    await scanAndChoose("Pasta");

    expect(await screen.findByLabelText("Item name")).toHaveValue("Spaghetti no. 5");
    expect(screen.getByLabelText("Brand (optional)")).toHaveValue("Barilla");
    expect(screen.getByLabelText("Barcode (optional)")).toHaveValue(BARCODE);
    expect(screen.getByLabelText("Package size")).toHaveValue(450);
    expect(screen.getByLabelText("Unit")).toHaveValue("g");
    expect(lookup.asked).toEqual([BARCODE]);

    await userEvent.clear(screen.getByLabelText("Item name"));
    await userEvent.type(screen.getByLabelText("Item name"), "Barilla spaghetti");
    await userEvent.click(screen.getByRole("button", { name: "Add item" }));

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(catalog.requests.find((r) => r.path === "/products/1/items")?.body).toMatchObject({
      name: "Barilla spaghetti",
      brand: "Barilla",
      packageSize: 0.45,
      barcode: BARCODE,
    });
  });

  it("leave the form empty except the barcode when nothing is found", async () => {
    setUp(barcodeLookupApi());

    await scanAndChoose("Pasta");

    expect(await screen.findByLabelText("Barcode (optional)")).toHaveValue(BARCODE);
    expect(screen.getByLabelText("Item name")).toHaveValue("");
    expect(screen.getByLabelText("Brand (optional)")).toHaveValue("");
    expect(screen.getByLabelText("Package size")).toHaveValue(null);
  });

  it("leave the form empty when the lookup fails", async () => {
    setUp(barcodeLookupApi({}, { fail: true }));

    await scanAndChoose("Pasta");

    expect(await screen.findByLabelText("Barcode (optional)")).toHaveValue(BARCODE);
    expect(screen.getByLabelText("Item name")).toHaveValue("");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("show the quantity as a hint, not a size, when it does not fit the Product's Measure", async () => {
    setUp(barcodeLookupApi({ [BARCODE]: suggestionFixture({ quantity: "1 L", size: 1, measure: "Volume" }) }));

    await scanAndChoose("Pasta");

    expect(await screen.findByLabelText("Item name")).toHaveValue("Spaghetti no. 5");
    expect(screen.getByLabelText("Package size")).toHaveValue(null);
    expect(screen.getByText(/lists the quantity as 1 L/)).toBeInTheDocument();
  });

  it("show a quantity that is only text as a hint, with no size", async () => {
    setUp(barcodeLookupApi({ [BARCODE]: suggestionFixture({ quantity: "2 x 100 g", size: null, measure: null }) }));

    await scanAndChoose("Pasta");

    expect(await screen.findByLabelText("Item name")).toHaveValue("Spaghetti no. 5");
    expect(screen.getByLabelText("Package size")).toHaveValue(null);
    expect(screen.getByText(/lists the quantity as 2 x 100 g/)).toBeInTheDocument();
  });

  it("wait with a Looking up message, and the wait can be skipped to type", async () => {
    let release!: () => void;
    const slow = new Promise<void>((resolve) => (release = resolve));
    setUp(barcodeLookupApi({ [BARCODE]: suggestionFixture() }, { delay: slow }));

    await scanAndChoose("Pasta");

    expect(await screen.findByText("Looking up…")).toBeInTheDocument();
    expect(screen.queryByLabelText("Item name")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Type it myself" }));

    expect(await screen.findByLabelText("Item name")).toHaveValue("");
    expect(screen.getByLabelText("Barcode (optional)")).toHaveValue(BARCODE);
    release();
    await userEvent.type(screen.getByLabelText("Item name"), "Mine");
    expect(screen.getByLabelText("Item name")).toHaveValue("Mine");
  });
});
