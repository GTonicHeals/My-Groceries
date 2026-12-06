import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import App from "../../App";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

const milk = () =>
  productFixture({
    id: 1,
    name: "2% milk",
    measure: "Volume",
    items: [
      itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", brand: "Natrel", packageSize: 2 }),
      itemFixture({ id: 12, productId: 1, name: "Lactantia 2% milk 250 mL", brand: null, packageSize: 0.25 }),
    ],
  });

const rowOf = (name: string) => screen.getByText(name).closest("li")!;

describe("Product screen", () => {
  it("shows the Product, its Measure and its Items with their sizes", async () => {
    server.use(...catalogApi([milk()]).handlers);
    renderWithProviders(<App />, { route: "/products/1" });

    expect(await screen.findByRole("heading", { name: "2% milk" })).toBeInTheDocument();
    expect(screen.getByText("Counted by Volume (sizes in L)")).toBeInTheDocument();
    expect(rowOf("Natrel 2% milk 2 L")).toHaveTextContent("Natrel");
    expect(rowOf("Natrel 2% milk 2 L")).toHaveTextContent("2 L");
    expect(rowOf("Lactantia 2% milk 250 mL")).toHaveTextContent("250 mL");
  });

  it("does not let the Measure be changed", async () => {
    server.use(...catalogApi([milk()]).handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("heading", { name: "2% milk" });

    expect(screen.queryByLabelText("Measure")).not.toBeInTheDocument();
  });

  it("says so when the Product does not exist", async () => {
    server.use(...catalogApi().handlers);
    renderWithProviders(<App />, { route: "/products/404" });

    expect(await screen.findByText("This Product was not found.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Back to Products" })).toHaveAttribute("href", "/products");
  });

  it("renames the Product", async () => {
    const api = catalogApi([milk()]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("heading", { name: "2% milk" });

    const name = screen.getByLabelText("Product name");
    await userEvent.clear(name);
    await userEvent.type(name, "Lactantia 2% milk");
    await userEvent.click(screen.getByRole("button", { name: "Rename" }));

    expect(await screen.findByRole("heading", { name: "Lactantia 2% milk" })).toBeInTheDocument();
    expect(api.requests).toEqual([{ method: "PUT", path: "/products/1", body: { name: "Lactantia 2% milk" } }]);
  });

  it("shows the reason when a rename is refused", async () => {
    server.use(...catalogApi([milk()]).handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("heading", { name: "2% milk" });

    await userEvent.clear(screen.getByLabelText("Product name"));
    await userEvent.click(screen.getByRole("button", { name: "Rename" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Name is required.");
  });

  it("edits an Item, showing its size in natural units and saving it in base units", async () => {
    const api = catalogApi([milk()]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByText("Lactantia 2% milk 250 mL");

    await userEvent.click(screen.getByRole("button", { name: "Edit Lactantia 2% milk 250 mL" }));
    const form = screen.getByRole("form", { name: "Edit item" });
    expect(within(form).getByLabelText("Package size")).toHaveValue(250);
    expect(within(form).getByLabelText("Unit")).toHaveValue("mL");

    await userEvent.clear(within(form).getByLabelText("Brand (optional)"));
    await userEvent.type(within(form).getByLabelText("Brand (optional)"), "Lactantia");
    await userEvent.clear(within(form).getByLabelText("Package size"));
    await userEvent.type(within(form).getByLabelText("Package size"), "1");
    await userEvent.selectOptions(within(form).getByLabelText("Unit"), "L");
    await userEvent.click(within(form).getByRole("button", { name: "Save" }));

    await screen.findByText("1 L");
    expect(rowOf("Lactantia 2% milk 250 mL")).toHaveTextContent("Lactantia");
    expect(api.requests).toEqual([
      { method: "PUT", path: "/items/12", body: { name: "Lactantia 2% milk 250 mL", brand: "Lactantia", soldAs: "Volume", packageSize: 1, conversion: null, barcode: null } },
    ]);
  });

  it("deletes an Item after confirming", async () => {
    const api = catalogApi([milk()]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByText("Natrel 2% milk 2 L");

    await userEvent.click(screen.getByRole("button", { name: "Delete Natrel 2% milk 2 L" }));
    const dialog = screen.getByRole("alertdialog");
    expect(dialog).toHaveTextContent("Delete Natrel 2% milk 2 L?");
    await userEvent.click(within(dialog).getByRole("button", { name: "Delete" }));

    await waitUntilGone("Natrel 2% milk 2 L");
    expect(screen.getByText("Lactantia 2% milk 250 mL")).toBeInTheDocument();
    expect(api.requests).toEqual([{ method: "DELETE", path: "/items/11", body: undefined }]);
  });

  it("keeps the Item when the confirmation is cancelled", async () => {
    const api = catalogApi([milk()]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByText("Natrel 2% milk 2 L");

    await userEvent.click(screen.getByRole("button", { name: "Delete Natrel 2% milk 2 L" }));
    await userEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Cancel" }));

    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    expect(screen.getByText("Natrel 2% milk 2 L")).toBeInTheDocument();
    expect(api.requests).toEqual([]);
  });

  it("deletes the Product with its Items after confirming, and returns to the list", async () => {
    const api = catalogApi([milk()]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("heading", { name: "2% milk" });

    await userEvent.click(screen.getByRole("button", { name: "Delete product" }));
    const dialog = screen.getByRole("alertdialog");
    expect(dialog).toHaveTextContent("Delete 2% milk?");
    expect(dialog).toHaveTextContent("Its 2 Items are deleted with it.");
    await userEvent.click(within(dialog).getByRole("button", { name: "Delete" }));

    expect(await screen.findByRole("heading", { name: "Products" })).toBeInTheDocument();
    expect(await screen.findByText("No Products yet. Add your first one above.")).toBeInTheDocument();
    expect(api.requests).toEqual([{ method: "DELETE", path: "/products/1", body: undefined }]);
  });

  it("explains why a Product with Sightings cannot be deleted, and keeps it", async () => {
    const reason = "This Product has Sightings. Delete them first.";
    server.use(...catalogApi([milk()], { refuseDeleteWith: reason }).handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("heading", { name: "2% milk" });

    await userEvent.click(screen.getByRole("button", { name: "Delete product" }));
    await userEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Delete" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(reason);
    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "2% milk" })).toBeInTheDocument();
  });

  it("explains why an Item with Sightings cannot be deleted", async () => {
    const reason = "This Item has Sightings. Delete them first.";
    server.use(...catalogApi([milk()], { refuseDeleteWith: reason }).handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByText("Natrel 2% milk 2 L");

    await userEvent.click(screen.getByRole("button", { name: "Delete Natrel 2% milk 2 L" }));
    await userEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Delete" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(reason);
    expect(screen.getByText("Natrel 2% milk 2 L")).toBeInTheDocument();
  });

  it("requires a package size before adding an Item", async () => {
    const api = catalogApi([milk()]);
    server.use(...api.handlers);
    renderWithProviders(<App />, { route: "/products/1" });
    await screen.findByRole("heading", { name: "2% milk" });

    await userEvent.type(screen.getByLabelText("Item name"), "Mystery milk");
    await userEvent.click(screen.getByRole("button", { name: "Add item" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Package size must be more than zero.");
    expect(api.requests).toEqual([]);
  });
});

async function waitUntilGone(text: string) {
  await vi.waitFor(() => expect(screen.queryByText(text)).not.toBeInTheDocument());
}
