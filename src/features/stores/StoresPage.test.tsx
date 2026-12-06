import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import App from "../../App";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { chainFixture, storesApi } from "../../test/storesApi";
import { storeFixture } from "../../test/sightingsApi";

const stores = () => [
  storeFixture({ id: 1, name: "Maxi Laurier" }),
  storeFixture({ id: 2, name: "IGA Plateau", chainId: 2 }),
];
const chains = () => [chainFixture({ id: 1, name: "Maxi" }), chainFixture({ id: 2, name: "IGA" })];

function open(api: ReturnType<typeof storesApi>) {
  server.use(...api.handlers);
  renderWithProviders(<App />, { route: "/stores" });
}

describe("Managing Stores", () => {
  it("lists the Stores with their Chain", async () => {
    open(storesApi({ stores: stores(), chains: chains() }));

    expect(await screen.findByLabelText("Name of Maxi Laurier")).toHaveValue("Maxi Laurier");
    expect(screen.getByLabelText("Chain of Maxi Laurier")).toHaveValue("");
    expect(await screen.findByLabelText("Chain of IGA Plateau")).toHaveValue("2");
  });

  it("renames a Store", async () => {
    const api = storesApi({ stores: stores(), chains: chains() });
    open(api);

    const name = await screen.findByLabelText("Name of Maxi Laurier");
    await userEvent.clear(name);
    await userEvent.type(name, "Maxi Laurier-Est");
    await userEvent.click(screen.getByRole("button", { name: "Save Maxi Laurier" }));

    expect(await screen.findByLabelText("Name of Maxi Laurier-Est")).toHaveValue("Maxi Laurier-Est");
    expect(api.requests.at(-1)).toEqual({ method: "PUT", path: "/stores/1", body: { name: "Maxi Laurier-Est", chainId: null } });
  });

  it("puts a Store in a Chain and takes it out again", async () => {
    const api = storesApi({ stores: stores(), chains: chains() });
    open(api);

    await userEvent.selectOptions(await screen.findByLabelText("Chain of Maxi Laurier"), "Maxi");
    await userEvent.click(screen.getByRole("button", { name: "Save Maxi Laurier" }));
    await screen.findByLabelText("Name of Maxi Laurier");
    expect(api.stores[0].chainId).toBe(1);

    await userEvent.selectOptions(screen.getByLabelText("Chain of Maxi Laurier"), "No Chain");
    await userEvent.click(screen.getByRole("button", { name: "Save Maxi Laurier" }));
    await screen.findByLabelText("Name of Maxi Laurier");
    expect(api.requests.at(-1)?.body).toEqual({ name: "Maxi Laurier", chainId: null });
    expect(api.stores[0].chainId).toBeNull();
  });

  it("removes a Store after confirming", async () => {
    const api = storesApi({ stores: stores(), chains: chains() });
    open(api);

    await userEvent.click(await screen.findByRole("button", { name: "Remove Maxi Laurier" }));
    const dialog = await screen.findByRole("alertdialog");
    await userEvent.click(within(dialog).getByRole("button", { name: "Remove Store" }));

    await screen.findByLabelText("Name of IGA Plateau");
    expect(screen.queryByLabelText("Name of Maxi Laurier")).not.toBeInTheDocument();
    expect(api.stores.map((s) => s.name)).toEqual(["IGA Plateau"]);
  });

  it("explains why a Store with Sightings is not removed, and keeps it", async () => {
    const api = storesApi({ stores: stores(), chains: chains(), sightingCounts: { 1: 3 } });
    open(api);

    await userEvent.click(await screen.findByRole("button", { name: "Remove Maxi Laurier" }));
    await userEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Remove Store" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("This Store has 3 Sightings, so it cannot be removed.");
    expect(screen.getByLabelText("Name of Maxi Laurier")).toBeInTheDocument();
    expect(api.stores).toHaveLength(2);
  });

  it("keeps the Store when removing is cancelled", async () => {
    const api = storesApi({ stores: stores(), chains: chains() });
    open(api);

    await userEvent.click(await screen.findByRole("button", { name: "Remove Maxi Laurier" }));
    await userEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Cancel" }));

    expect(api.requests).toEqual([]);
    expect(screen.getByLabelText("Name of Maxi Laurier")).toBeInTheDocument();
  });

  it("says so when there are no Stores", async () => {
    open(storesApi());

    expect(await screen.findByText(/No Stores yet/)).toBeInTheDocument();
  });
});

describe("Managing Chains", () => {
  it("creates a Chain, which a Store can then join", async () => {
    const api = storesApi({ stores: stores() });
    open(api);

    await userEvent.type(await screen.findByLabelText("New Chain name"), "  Metro ");
    await userEvent.click(screen.getByRole("button", { name: "Add Chain" }));

    expect(await screen.findByLabelText("Chain name Metro")).toHaveValue("Metro");
    expect(screen.getByLabelText("New Chain name")).toHaveValue("");
    expect(within(screen.getByLabelText("Chain of Maxi Laurier")).getByRole("option", { name: "Metro" })).toBeInTheDocument();
  });

  it("shows the server's message for a duplicate name, ignoring case", async () => {
    open(storesApi({ chains: chains() }));

    await userEvent.type(await screen.findByLabelText("New Chain name"), "MAXI");
    await userEvent.click(screen.getByRole("button", { name: "Add Chain" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("You already have a Chain named MAXI.");
  });

  it("renames a Chain", async () => {
    const api = storesApi({ chains: chains() });
    open(api);

    const name = await screen.findByLabelText("Chain name Maxi");
    await userEvent.clear(name);
    await userEvent.type(name, "Maxi & Cie");
    await userEvent.click(screen.getByRole("button", { name: "Save Chain Maxi" }));

    expect(await screen.findByLabelText("Chain name Maxi & Cie")).toBeInTheDocument();
    expect(api.requests.at(-1)).toEqual({ method: "PUT", path: "/chains/1", body: { name: "Maxi & Cie" } });
  });

  it("removes a Chain and leaves its Stores without a Chain", async () => {
    const api = storesApi({ stores: stores(), chains: chains() });
    open(api);

    await userEvent.click(await screen.findByRole("button", { name: "Remove Chain IGA" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("Its Stores stay on your list, without a Chain.");
    await userEvent.click(within(dialog).getByRole("button", { name: "Remove Chain" }));

    await screen.findByLabelText("Chain name Maxi");
    expect(screen.queryByLabelText("Chain name IGA")).not.toBeInTheDocument();
    expect(await screen.findByLabelText("Chain of IGA Plateau")).toHaveValue("");
    expect(screen.getByLabelText("Name of IGA Plateau")).toBeInTheDocument();
    // The row follows the Store: nothing to save, so the dead Chain id is never sent.
    expect(screen.getByRole("button", { name: "Save IGA Plateau" })).toBeDisabled();
    expect(api.requests.filter((r) => r.method === "PUT" && r.path.startsWith("/stores"))).toEqual([]);
  });
});
