import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { afterEach, describe, expect, it, vi } from "vitest";
import App from "../../App";
import type { CutOffs, Product, Store } from "../../api/types";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { cutOffsFixture } from "../../test/cutOffsApi";
import { fakeGeolocation } from "../../test/fakeGeolocation";
import { fakeScanner } from "../../test/fakeScanner";
import { meFixture, settingsFixture } from "../../test/fixtures";
import { networkDown, openAppOnline, savedOfflineCopy } from "../../test/offline";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingsApi, storeFixture } from "../../test/sightingsApi";

// The phone opens the app online once (which saves the offline copy), then loses the network or the server.
// Cut-offs: Best price 2, Deal below 2.7 per L; the Item is 2 L, so a tag price of 4 is 2.00 / L.

/** The barcode on the package, a 12-digit UPC-A; the server stores it as the EAN-13 "0" + code. */
const UPC_A = "012345678905";
const HERE = { latitude: 45.5017, longitude: -73.5673 };

const milk = () =>
  productFixture({
    id: 1,
    name: "2% milk",
    measure: "Volume",
    items: [itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", brand: "Natrel", packageSize: 2, barcode: "0" + UPC_A })],
  });
const maxi = () => storeFixture({ id: 1, name: "Maxi Laurier", ...HERE });

function account(
  id: string,
  { products = [milk()], stores = [maxi()], cutOffs = [cutOffsFixture({ productId: 1 })] }: { products?: Product[]; stores?: Store[]; cutOffs?: CutOffs[] } = {},
) {
  const catalog = catalogApi(products);
  const sightings = sightingsApi({ products: catalog.products, stores });
  server.use(
    http.get("/api/me", () => HttpResponse.json(meFixture({ id, email: `${id}@example.test` }))),
    http.get("/api/settings", () => HttpResponse.json(settingsFixture({ currencySymbol: "€" }))),
    http.get("/api/cut-offs", () => HttpResponse.json(cutOffs)),
    http.get("/api/products/:id/cut-offs", ({ params }) => HttpResponse.json(cutOffs.find((c) => c.productId === Number(params.id)))),
    ...catalog.handlers,
    ...sightings.handlers,
  );
  return { catalog, sightings };
}

const enterPrice = (price: string) => userEvent.type(screen.getByLabelText("Price on the tag"), price);
const verdict = () => screen.findByRole("region", { name: "Verdict" });
const offlineNote = () => screen.findByRole("status", { name: "Offline" });

async function findItem(text: string) {
  await userEvent.type(await screen.findByLabelText("Find an Item"), text);
}

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("Verdicts with the network down", () => {
  it("scans a known barcode, picks the Store from GPS and gives a Verdict, all from the offline copy", async () => {
    const assign = vi.fn();
    vi.stubGlobal("location", { ...window.location, assign });
    account("account-a");
    await openAppOnline("account-a");
    networkDown();
    const camera = fakeScanner();

    renderWithProviders(<App />, {
      route: "/scan",
      scanner: camera.scanner,
      geolocator: fakeGeolocation({ fix: { ...HERE, accuracy: 10 } }).geolocator,
    });
    await waitFor(() => expect(camera.running).toBe(true));
    camera.emit(UPC_A);

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(await screen.findByText("Natrel 2% milk 2 L")).toBeInTheDocument();
    expect(await screen.findByText("Picked Maxi Laurier from your location.")).toBeInTheDocument();
    expect(screen.getByLabelText("Store")).toHaveDisplayValue("Maxi Laurier");
    await enterPrice("4");
    const shown = await verdict();
    expect(shown).toHaveTextContent("Best price");
    expect(shown).toHaveTextContent("€2.00 / L"); // the account's settings, from the copy too
    expect(await offlineNote()).toHaveTextContent(/^Offline — saved copy from /);
    expect(assign).not.toHaveBeenCalled(); // no network is not a reason to sign in again
  });

  it("finds a typed barcode in the offline copy the way the server does (trimmed, UPC-A as EAN-13)", async () => {
    account("account-a");
    await openAppOnline("account-a");
    networkDown();
    renderWithProviders(<App />, { route: "/scan", scanner: fakeScanner().scanner });

    await userEvent.type(screen.getByLabelText("Barcode"), `  ${UPC_A} `);
    await userEvent.click(screen.getByRole("button", { name: "Look up" }));

    expect(await screen.findByRole("heading", { name: "Record a price" })).toBeInTheDocument();
    expect(await screen.findByText("Natrel 2% milk 2 L")).toBeInTheDocument();
  });

  it("with the server off, opens and shows Verdicts from the offline copy, saying when it was saved", async () => {
    account("account-a");
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date(2026, 11, 5, 9, 30));
    await openAppOnline("account-a");
    vi.useRealTimers();
    networkDown();

    renderWithProviders(<App />);

    await waitFor(async () => expect(await offlineNote()).toHaveTextContent("Offline — saved copy from 2026-12-05 09:30"));
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("link", { name: "Record a price" }));
    await findItem("natrel");
    await userEvent.click(await screen.findByRole("button", { name: /^Natrel 2% milk 2 L/ }));
    await userEvent.selectOptions(screen.getByLabelText("Store"), "Maxi Laurier");
    await enterPrice("5.5");
    expect(within(await verdict()).getByText("Not a deal")).toBeInTheDocument();
  });

  it("keeps what was entered and says the price is not saved, when saving with the network down", async () => {
    account("account-a");
    await openAppOnline("account-a");
    networkDown();
    renderWithProviders(<App />, { route: "/record" });
    await findItem("natrel");
    await userEvent.click(await screen.findByRole("button", { name: /^Natrel 2% milk 2 L/ }));
    await userEvent.selectOptions(screen.getByLabelText("Store"), "Maxi Laurier");
    await enterPrice("4");

    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The server can't be reached, so this price isn't saved yet. What you entered is still here: save again once you're back online.",
    );
    expect(screen.getByLabelText("Price on the tag")).toHaveValue(4);
    expect(screen.getByText("Natrel 2% milk 2 L")).toBeInTheDocument();
    expect(screen.getByLabelText("Store")).toHaveDisplayValue("Maxi Laurier");
  });
});

describe("The offline copy", () => {
  it("is refreshed after each write", async () => {
    account("account-a");
    await openAppOnline("account-a");
    const online = renderWithProviders(<App />, { route: "/record" });
    await userEvent.type(await screen.findByLabelText("New Store name"), "Corner shop");
    await userEvent.click(screen.getByRole("button", { name: "Add Store" }));
    expect(await screen.findByRole("option", { name: "Corner shop", selected: true })).toBeInTheDocument();
    await waitFor(async () => expect((await savedOfflineCopy())?.stores.map((s) => s.name)).toContain("Corner shop"));
    online.unmount();

    networkDown();
    renderWithProviders(<App />, { route: "/record" });

    expect(await within(screen.getByLabelText("Store")).findByRole("option", { name: "Corner shop" })).toBeInTheDocument();
  });

  it("is replaced by the new account's when another account signs in", async () => {
    account("account-a");
    await openAppOnline("account-a");
    const bread = productFixture({ id: 2, name: "Bread", measure: "Count", items: [itemFixture({ id: 21, productId: 2, name: "Pom white bread", brand: "Pom", soldAs: "Count", packageSize: 1 })] });
    account("account-b", { products: [bread], stores: [], cutOffs: [cutOffsFixture({ productId: 2 })] });
    await openAppOnline("account-b");
    networkDown();

    renderWithProviders(<App />, { route: "/record" });
    await findItem("natrel");
    expect(await screen.findByText("No Item matches.")).toBeInTheDocument();
    await userEvent.clear(screen.getByLabelText("Find an Item"));
    await findItem("pom");
    expect(await screen.findByRole("button", { name: /^Pom white bread/ })).toBeInTheDocument();
  });

  it("of another account is wiped as soon as a different account signs in, even if the new copy can't be fetched", async () => {
    account("account-a");
    await openAppOnline("account-a");
    server.use(
      http.get("/api/me", () => HttpResponse.json(meFixture({ id: "account-b" }))),
      http.get("/api/cut-offs", () => HttpResponse.error()),
    );
    renderWithProviders(<App />);
    await waitFor(async () => expect(await savedOfflineCopy()).toBeUndefined());
    networkDown();

    renderWithProviders(<App />, { route: "/record" });
    await findItem("natrel");

    expect(await screen.findByText("No Item matches.")).toBeInTheDocument();
    expect(screen.queryByRole("status", { name: "Offline" })).not.toBeInTheDocument();
  });

  it("is not used when the server answers, even with a refusal: signing in again is", async () => {
    const assign = vi.fn();
    vi.stubGlobal("location", { ...window.location, assign });
    account("account-a");
    await openAppOnline("account-a");
    server.use(http.all("/api/*", () => new HttpResponse(null, { status: 401 })));

    renderWithProviders(<App />, { route: "/products" });

    await waitFor(() => expect(assign).toHaveBeenCalledWith(expect.stringMatching(/^\/Account\/Login/)));
    expect(screen.queryByText("2% milk")).not.toBeInTheDocument();
    expect(screen.queryByRole("status", { name: "Offline" })).not.toBeInTheDocument();
  });
});
