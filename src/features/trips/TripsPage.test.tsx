import { screen, within } from "@testing-library/react";
import { http, HttpResponse } from "msw";
import { describe, expect, it } from "vitest";
import App from "../../App";
import type { Settings } from "../../api/types";
import { settingsFixture } from "../../test/fixtures";
import { accountApi } from "../../test/offline";
import { receiptsApi, tripFixture } from "../../test/receiptsApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

function openTrips(settings: Partial<Settings>) {
  accountApi("sam");
  server.use(
    http.get("/api/settings", () => HttpResponse.json(settingsFixture({ currencySymbol: "€", ...settings }))),
    ...receiptsApi({
      trips: [
        tripFixture({ id: 1, storeName: "Maxi Laurier", date: "2026-11-20", total: 42.1, receiptId: 3 }),
        tripFixture({ id: 2, storeName: "Épicerie Marché & Fils", date: "2026-12-01", total: 12.5, receiptId: 4 }),
      ],
    }).handlers,
  );
  renderWithProviders(<App />, { route: "/trips" });
}

const rows = async () => within(await screen.findByRole("list", { name: "Trips" })).getAllByRole("listitem");

describe("The My Budget link on a Trip", () => {
  it("opens My Budget's Activity page prefilled, in a new tab", async () => {
    openTrips({ myBudgetAddress: "https://budget.example.test/money/", myBudgetCategory: "Groceries & Co" });

    const [newer, older] = await rows();

    const link = await within(newer).findByRole("link", { name: "Send to My Budget" });
    expect(link).toHaveAttribute(
      "href",
      "https://budget.example.test/money/activity?add=1&amount=12.50&date=2026-12-01&category=Groceries+%26+Co&note=%C3%89picerie+March%C3%A9+%26+Fils",
    );
    expect(link).toHaveAttribute("target", "_blank");
    expect(link).toHaveAttribute("rel", "noopener noreferrer");
    expect(within(older).getByRole("link", { name: "Send to My Budget" })).toHaveAttribute(
      "href",
      "https://budget.example.test/money/activity?add=1&amount=42.10&date=2026-11-20&category=Groceries+%26+Co&note=Maxi+Laurier",
    );
  });

  it("leaves the category out when none is set", async () => {
    openTrips({ myBudgetAddress: "https://budget.example.test", myBudgetCategory: "" });

    const [, older] = await rows();

    expect(await within(older).findByRole("link", { name: "Send to My Budget" })).toHaveAttribute(
      "href",
      "https://budget.example.test/activity?add=1&amount=42.10&date=2026-11-20&note=Maxi+Laurier",
    );
  });

  it("is not shown anywhere without a My Budget address", async () => {
    openTrips({ myBudgetAddress: "", myBudgetCategory: "Groceries" });

    const [first] = await rows();
    await within(first).findByText("€12.50");

    expect(screen.queryByRole("link", { name: /My Budget/ })).not.toBeInTheDocument();
  });
});
