import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { describe, expect, it, vi } from "vitest";
import App from "../../App";
import type { Settings } from "../../api/types";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

function fakeSettings(initial: Partial<Settings> = {}) {
  let current: Settings = { currencySymbol: "€", displayUnits: "US", lookbackDays: 180, dealMarginPercent: 10, myBudgetAddress: "", myBudgetCategory: "", ...initial };
  const puts: unknown[] = [];
  server.use(
    http.get("/api/settings", () => HttpResponse.json(current)),
    http.put("/api/settings", async ({ request }) => {
      const body = (await request.json()) as Settings;
      puts.push(body);
      if (body.lookbackDays < 1) {
        return HttpResponse.json({ title: "Bad Request", status: 400, detail: "Lookback window is 1 to 3650 days." }, { status: 400 });
      }
      current = body;
      return HttpResponse.json(current);
    }),
  );
  return puts;
}

describe("Settings", () => {
  it("is reachable from home and shows the lookback window and Deal margin", async () => {
    fakeSettings({ lookbackDays: 120, dealMarginPercent: 15 });
    renderWithProviders(<App />);

    await userEvent.click(await screen.findByRole("link", { name: "Settings" }));

    expect(await screen.findByRole("heading", { name: "Settings" })).toBeInTheDocument();
    expect(await screen.findByLabelText("Lookback window (days)")).toHaveValue(120);
    expect(screen.getByLabelText("Deal margin (%)")).toHaveValue(15);
  });

  it("links to the passkeys page, where passkeys are added and removed", async () => {
    fakeSettings();
    renderWithProviders(<App />, { route: "/settings" });

    const link = await screen.findByRole("link", { name: "Manage passkeys" });

    expect(link).toHaveAttribute("href", "/Account/Manage/Passkeys");
  });

  it("shows the currency symbol and display units", async () => {
    fakeSettings({ currencySymbol: "£", displayUnits: "Metric" });
    renderWithProviders(<App />, { route: "/settings" });

    expect(await screen.findByLabelText("Currency symbol")).toHaveValue("£");
    expect(screen.getByLabelText("Display units")).toHaveValue("Metric");
  });

  it("saves a new currency symbol and display units", async () => {
    const puts = fakeSettings({ currencySymbol: "$", displayUnits: "Metric" });
    renderWithProviders(<App />, { route: "/settings" });
    const symbol = await screen.findByLabelText("Currency symbol");
    await vi.waitFor(() => expect(symbol).toHaveValue("$"));

    await userEvent.clear(symbol);
    await userEvent.type(symbol, "CHF");
    await userEvent.selectOptions(screen.getByLabelText("Display units"), "US");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Saved");
    expect(puts).toEqual([{ currencySymbol: "CHF", displayUnits: "US", lookbackDays: 180, dealMarginPercent: 10, myBudgetAddress: "", myBudgetCategory: "" }]);
  });

  it("saves the new values", async () => {
    const puts = fakeSettings();
    renderWithProviders(<App />, { route: "/settings" });
    const days = await screen.findByLabelText("Lookback window (days)");
    await vi.waitFor(() => expect(days).toHaveValue(180));

    await userEvent.clear(days);
    await userEvent.type(days, "90");
    await userEvent.clear(screen.getByLabelText("Deal margin (%)"));
    await userEvent.type(screen.getByLabelText("Deal margin (%)"), "20");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Saved");
    expect(puts).toEqual([{ currencySymbol: "€", displayUnits: "US", lookbackDays: 90, dealMarginPercent: 20, myBudgetAddress: "", myBudgetCategory: "" }]);
  });

  it("saves the My Budget address and category", async () => {
    const puts = fakeSettings();
    renderWithProviders(<App />, { route: "/settings" });
    const address = await screen.findByLabelText("My Budget address");
    await vi.waitFor(() => expect(screen.getByLabelText("Lookback window (days)")).toHaveValue(180));

    await userEvent.type(address, "https://budget.example.test/money");
    await userEvent.type(screen.getByLabelText("My Budget category"), "Groceries");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Saved");
    expect(puts).toEqual([
      expect.objectContaining({ myBudgetAddress: "https://budget.example.test/money", myBudgetCategory: "Groceries" }),
    ]);
  });

  it("shows the saved My Budget address and category", async () => {
    fakeSettings({ myBudgetAddress: "https://budget.example.test", myBudgetCategory: "Food" });
    renderWithProviders(<App />, { route: "/settings" });

    expect(await screen.findByLabelText("My Budget address")).toHaveValue("https://budget.example.test");
    expect(screen.getByLabelText("My Budget category")).toHaveValue("Food");
  });

  it("shows the server's reason when the values are refused", async () => {
    fakeSettings();
    renderWithProviders(<App />, { route: "/settings" });
    const days = await screen.findByLabelText("Lookback window (days)");
    await vi.waitFor(() => expect(days).toHaveValue(180));

    await userEvent.clear(days);
    await userEvent.type(days, "0");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Lookback window is 1 to 3650 days.");
  });
});
