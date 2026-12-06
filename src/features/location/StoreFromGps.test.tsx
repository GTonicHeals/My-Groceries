import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it } from "vitest";
import App from "../../App";
import type { Store } from "../../api/types";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { fakeGeolocation } from "../../test/fakeGeolocation";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingsApi, storeFixture } from "../../test/sightingsApi";
import type { Fix } from "./detectStore";
import type { LocationFailure } from "./geolocation";

const milk = () =>
  productFixture({
    id: 1,
    name: "2% milk",
    measure: "Volume",
    items: [itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", brand: "Natrel", packageSize: 2 })],
  });

// 0.001 degrees of latitude is about 111 m.
const standing: Fix = { latitude: 45.5, longitude: -73.6, accuracy: 15 };
const maxi = storeFixture({ id: 1, name: "Maxi Laurier", latitude: 45.5003, longitude: -73.6 });
const iga = storeFixture({ id: 2, name: "IGA", latitude: 45.52, longitude: -73.6 });
const corner = storeFixture({ id: 3, name: "Corner shop" });

const urls: string[] = [];
const onRequest = ({ request }: { request: Request }) => void urls.push(request.url);
server.events.on("request:start", onRequest);
afterEach(() => {
  urls.length = 0;
});

function setUp(stores: Store[], fix?: Fix, failWith?: LocationFailure) {
  const catalog = catalogApi([milk()]);
  const api = sightingsApi({ products: catalog.products, stores });
  server.use(...catalog.handlers, ...api.handlers);
  const gps = fakeGeolocation({ fix, failWith });
  renderWithProviders(<App />, { route: "/record", geolocator: gps.geolocator });
  return { api, gps };
}

const storeSelect = () => screen.findByLabelText("Store");

describe("Store from GPS", () => {
  it("picks the nearest known Store within 150 m", async () => {
    const { gps } = setUp([iga, maxi, corner], standing);

    await waitFor(async () => expect(await storeSelect()).toHaveDisplayValue("Maxi Laurier"));
    expect(screen.getByText("Picked Maxi Laurier from your location.")).toBeInTheDocument();
    expect(gps.reads).toBe(1);
  });

  it("lets the user change the Store it picked", async () => {
    setUp([iga, maxi], standing);
    await waitFor(async () => expect(await storeSelect()).toHaveDisplayValue("Maxi Laurier"));

    await userEvent.selectOptions(await storeSelect(), "IGA");

    expect(await storeSelect()).toHaveDisplayValue("IGA");
  });

  it("does not pick a Store with no position, and offers to name this place when nothing is near", async () => {
    setUp([corner, iga], standing);

    expect(await screen.findByText("No Store you know is near you.")).toBeInTheDocument();
    expect(await storeSelect()).toHaveDisplayValue("Choose a Store");
  });

  it("names a new Store at the user's position and picks it", async () => {
    const { api } = setUp([iga], standing);

    await userEvent.type(await screen.findByLabelText("Name of the Store you are in"), "  Metro Plaza ");
    await userEvent.click(screen.getByRole("button", { name: "Name this Store" }));

    await waitFor(async () => expect(await storeSelect()).toHaveDisplayValue("Metro Plaza"));
    expect(api.requests).toEqual([
      { method: "POST", path: "/stores", body: { name: "  Metro Plaza ", latitude: 45.5, longitude: -73.6 } },
    ]);
    expect(api.stores.at(-1)).toMatchObject({ name: "Metro Plaza", latitude: 45.5, longitude: -73.6 });
    expect(screen.queryByLabelText("Name of the Store you are in")).not.toBeInTheDocument();
  });

  it.each([
    ["denied", "Location is blocked for this site, so choose the Store from the list."],
    ["unavailable", "Your location is not available, so choose the Store from the list."],
    ["timeout", "Your location took too long, so choose the Store from the list."],
  ] as const)("asks the user to pick from the list when location is %s", async (reason, message) => {
    const { api } = setUp([maxi, iga], undefined, reason);

    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(await storeSelect()).toHaveDisplayValue("Choose a Store");
    expect(screen.queryByLabelText("Name of the Store you are in")).not.toBeInTheDocument();
    expect(api.requests).toEqual([]);
  });

  it("tries again on request", async () => {
    const { gps } = setUp([maxi], undefined, "timeout");

    await userEvent.click(await screen.findByRole("button", { name: "Try again" }));

    await waitFor(() => expect(gps.reads).toBe(2));
  });

  it("asks the user to pick from the list when the fix is too inaccurate, even beside a Store", async () => {
    const { api } = setUp([maxi], { ...standing, accuracy: 250 });

    expect(await screen.findByText("Your location is only accurate to 250 m, so choose the Store from the list.")).toBeInTheDocument();
    expect(await storeSelect()).toHaveDisplayValue("Choose a Store");
    expect(screen.queryByLabelText("Name of the Store you are in")).not.toBeInTheDocument();
    expect(api.requests).toEqual([]);
  });

  it("offers to save the spot as a picked Store's position, only when asked", async () => {
    const { api } = setUp([corner, iga], standing);
    await screen.findByText("No Store you know is near you.");

    await userEvent.selectOptions(await storeSelect(), "Corner shop");
    expect(api.requests).toEqual([]);
    await userEvent.click(await screen.findByRole("button", { name: "Save this spot as Corner shop's position" }));

    await waitFor(() => expect(screen.queryByRole("button", { name: /Save this spot/ })).not.toBeInTheDocument());
    expect(api.requests).toEqual([{ method: "PUT", path: "/stores/3/position", body: { latitude: 45.5, longitude: -73.6 } }]);
    expect(api.stores.find((s) => s.id === 3)).toMatchObject({ latitude: 45.5, longitude: -73.6 });
  });

  it("does not offer to save the spot for a Store that has a position, or without an accurate fix", async () => {
    setUp([maxi, iga, corner], { ...standing, accuracy: 250 });
    await screen.findByText(/only accurate to 250 m/);

    await userEvent.selectOptions(await storeSelect(), "Corner shop");

    expect(screen.queryByRole("button", { name: /Save this spot/ })).not.toBeInTheDocument();
  });

  it("does not offer to save the spot for a Store that already has a position", async () => {
    setUp([iga, corner], standing);
    await screen.findByText("No Store you know is near you.");

    await userEvent.selectOptions(await storeSelect(), "IGA");

    expect(screen.queryByRole("button", { name: /Save this spot/ })).not.toBeInTheDocument();
  });

  it("sends the user's position nowhere but as a new Store's position", async () => {
    const { api } = setUp([maxi], standing);
    await waitFor(async () => expect(await storeSelect()).toHaveDisplayValue("Maxi Laurier"));

    await userEvent.type(screen.getByLabelText("Find an Item"), "milk");
    await userEvent.click(await screen.findByRole("button", { name: /^Natrel 2% milk 2 L/ }));
    await userEvent.type(screen.getByLabelText("Price on the tag"), "5");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    await screen.findByText(/^Saved Natrel/);

    const sent = JSON.stringify(api.requests) + urls.join("\n");
    expect(api.requests.map((r) => r.path)).toEqual(["/sightings"]);
    for (const coordinate of ["45.5", "-73.6", "latitude", "longitude", "lat=", "lng="]) {
      expect(sent).not.toContain(coordinate);
    }
  });
});
