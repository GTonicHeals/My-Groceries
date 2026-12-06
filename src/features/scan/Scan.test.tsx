import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { describe, expect, it } from "vitest";
import App from "../../App";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { fakeScanner } from "../../test/fakeScanner";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingsApi, storeFixture } from "../../test/sightingsApi";

const BARCODE = "0059749893133";

const milk = () =>
  productFixture({
    id: 1,
    name: "2% milk",
    measure: "Volume",
    items: [itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", packageSize: 2, barcode: BARCODE })],
  });

function setUp() {
  const catalog = catalogApi([milk()]);
  const sightings = sightingsApi({ products: catalog.products, stores: [storeFixture({ id: 1, name: "IGA" })] });
  server.use(...catalog.handlers, ...sightings.handlers);
  return { catalog, sightings };
}

describe("Scan a barcode", () => {
  it("is reachable from Home and from the Record page", async () => {
    setUp();
    const { unmount } = renderWithProviders(<App />, { scanner: fakeScanner().scanner });
    await userEvent.click(await screen.findByRole("link", { name: "Scan a barcode" }));
    expect(await screen.findByRole("heading", { name: "Scan a barcode" })).toBeInTheDocument();
    unmount();

    renderWithProviders(<App />, { route: "/record", scanner: fakeScanner().scanner });
    await userEvent.click(await screen.findByRole("link", { name: "Scan a barcode" }));
    expect(await screen.findByRole("heading", { name: "Scan a barcode" })).toBeInTheDocument();
  });

  it("takes a known barcode straight to price entry for its Item, then a saved price", async () => {
    const { sightings } = setUp();
    const camera = fakeScanner();
    renderWithProviders(<App />, { route: "/scan", scanner: camera.scanner });
    await waitFor(() => expect(camera.running).toBe(true));

    camera.emit(BARCODE);

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(await screen.findByText("Natrel 2% milk 2 L")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Change Item" })).toBeInTheDocument();
    expect(camera.running).toBe(false);

    await userEvent.selectOptions(await screen.findByLabelText("Store"), "IGA");
    await userEvent.type(screen.getByLabelText("Price on the tag"), "5");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    expect(await screen.findByRole("status")).toHaveTextContent("Saved Natrel 2% milk 2 L at IGA");
    expect(sightings.requests[0]).toMatchObject({ body: { itemId: 11 } });
  });

  it("assigns an unknown barcode to a new Item on an existing Product, then goes to price entry", async () => {
    const { catalog } = setUp();
    const camera = fakeScanner();
    renderWithProviders(<App />, { route: "/scan", scanner: camera.scanner });
    await waitFor(() => expect(camera.running).toBe(true));

    camera.emit("4006381333931");

    expect(await screen.findByRole("heading", { name: "New barcode" })).toBeInTheDocument();
    await userEvent.click(await screen.findByRole("button", { name: "2% milk" }));
    expect(await screen.findByLabelText("Barcode (optional)")).toHaveValue("4006381333931");
    await userEvent.type(screen.getByLabelText("Item name"), "Beatrice 1 L");
    await userEvent.type(screen.getByLabelText("Package size"), "1");
    await userEvent.click(screen.getByRole("button", { name: "Add item" }));

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(await screen.findByText("Beatrice 1 L")).toBeInTheDocument();
    expect(catalog.requests.find((r) => r.path === "/products/1/items")?.body).toMatchObject({
      name: "Beatrice 1 L",
      barcode: "4006381333931",
    });
  });

  it("assigns an unknown barcode to a new Item on a new Product", async () => {
    const { catalog } = setUp();
    const camera = fakeScanner();
    renderWithProviders(<App />, { route: "/scan", scanner: camera.scanner });
    await waitFor(() => expect(camera.running).toBe(true));

    camera.emit("4006381333931");
    await userEvent.click(await screen.findByRole("button", { name: "New Product" }));
    await userEvent.type(screen.getByLabelText("Product name"), "Pasta");
    await userEvent.selectOptions(screen.getByLabelText("Counted by"), "Weight");
    await userEvent.click(screen.getByRole("button", { name: "Create Product" }));
    await userEvent.type(await screen.findByLabelText("Item name"), "Barilla spaghetti");
    await userEvent.type(screen.getByLabelText("Package size"), "450");
    await userEvent.click(screen.getByRole("button", { name: "Add item" }));

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(await screen.findByText("Barilla spaghetti")).toBeInTheDocument();
    const added = catalog.products.find((p) => p.name === "Pasta")!.items[0];
    expect(added).toMatchObject({ name: "Barilla spaghetti", barcode: "4006381333931" });
  });

  it("goes straight to price entry the next time the same barcode is scanned", async () => {
    setUp();
    const camera = fakeScanner();
    renderWithProviders(<App />, { route: "/scan", scanner: camera.scanner });
    await waitFor(() => expect(camera.running).toBe(true));
    camera.emit("4006381333931");
    await userEvent.click(await screen.findByRole("button", { name: "2% milk" }));
    await userEvent.type(await screen.findByLabelText("Item name"), "Beatrice 1 L");
    await userEvent.type(screen.getByLabelText("Package size"), "1");
    await userEvent.click(screen.getByRole("button", { name: "Add item" }));
    await screen.findByText("Beatrice 1 L");

    await userEvent.click(screen.getByRole("link", { name: "Scan a barcode" }));
    await waitFor(() => expect(camera.running).toBe(true));
    camera.emit("4006381333931");

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(await screen.findByText("Beatrice 1 L")).toBeInTheDocument();
  });

  it("says why the camera cannot be used and lets the barcode be typed", async () => {
    setUp();
    const camera = fakeScanner({ failWith: "Camera access was denied. Allow the camera for this site, or type the barcode." });
    renderWithProviders(<App />, { route: "/scan", scanner: camera.scanner });

    expect(await screen.findByRole("alert")).toHaveTextContent("Camera access was denied");
    await userEvent.type(screen.getByLabelText("Barcode"), BARCODE);
    await userEvent.click(screen.getByRole("button", { name: "Look up" }));

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(await screen.findByText("Natrel 2% milk 2 L")).toBeInTheDocument();
  });

  it("keeps scanning after a lookup fails, so the next scan goes through", async () => {
    setUp();
    let calls = 0;
    server.use(
      http.get("/api/items/by-barcode/:code", ({ params }) => {
        if (calls++ === 0) return HttpResponse.json({ title: "Bad Request", status: 400, detail: "Try again." }, { status: 400 });
        return HttpResponse.json({
          item: milk().items[0],
          product: { id: 1, name: "2% milk", measure: "Volume" },
          code: params.code,
        });
      }),
    );
    const camera = fakeScanner();
    renderWithProviders(<App />, { route: "/scan", scanner: camera.scanner });
    await waitFor(() => expect(camera.running).toBe(true));

    camera.emit(BARCODE);
    expect(await screen.findByRole("alert")).toHaveTextContent("Try again.");
    camera.emit(BARCODE);

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(await screen.findByText("Natrel 2% milk 2 L")).toBeInTheDocument();
  });

  it("can give up on an unknown barcode and scan again", async () => {
    setUp();
    const camera = fakeScanner();
    renderWithProviders(<App />, { route: "/scan", scanner: camera.scanner });
    await waitFor(() => expect(camera.running).toBe(true));
    camera.emit("4006381333931");
    await screen.findByRole("heading", { name: "New barcode" });
    expect(camera.running).toBe(false);

    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));

    expect(await screen.findByRole("heading", { name: "Scan a barcode" })).toBeInTheDocument();
    await waitFor(() => expect(camera.running).toBe(true));
  });
});
