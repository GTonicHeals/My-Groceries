import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { afterEach, describe, expect, it, vi } from "vitest";
import App from "../../App";
import { meFixture } from "../../test/fixtures";
import { tripFixture } from "../../test/receiptsApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

afterEach(() => vi.unstubAllGlobals());

describe("Home screen", () => {
  it("shows the app name and the signed-in account's email", async () => {
    server.use(http.get("/api/me", () => HttpResponse.json(meFixture({ email: "ana@example.test" }))));

    renderWithProviders(<App />);

    expect(screen.getByRole("link", { name: "My Groceries" })).toHaveAttribute("href", "/");
    expect(await screen.findByText("ana@example.test")).toBeInTheDocument();
  });

  it("offers Receipts and Trips when the server reads receipts", async () => {
    server.use(http.get("/api/receipts/availability", () => HttpResponse.json({ available: true })));

    renderWithProviders(<App />);

    expect(await screen.findByRole("link", { name: "Receipts" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Trips" })).toHaveAttribute("href", "/trips");
  });

  it("offers neither Receipts nor Trips when the server can't read receipts and the account has no Trips", async () => {
    let tripsRead = false;
    server.use(http.get("/api/trips", () => ((tripsRead = true), HttpResponse.json([]))));

    renderWithProviders(<App />);

    await vi.waitFor(() => expect(tripsRead).toBe(true));
    expect(await screen.findByRole("link", { name: "Stores" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Receipts" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Trips" })).not.toBeInTheDocument();
  });

  it("still offers Trips the account already has when the server no longer reads receipts", async () => {
    server.use(http.get("/api/trips", () => HttpResponse.json([tripFixture()])));

    renderWithProviders(<App />);

    expect(await screen.findByRole("link", { name: "Trips" })).toHaveAttribute("href", "/trips");
    expect(screen.queryByRole("link", { name: "Receipts" })).not.toBeInTheDocument();
  });

  it("signs out with the antiforgery token and goes to the sign-in page", async () => {
    const assign = vi.fn();
    vi.stubGlobal("location", { ...window.location, assign });
    let posted: URLSearchParams | undefined;
    server.use(
      http.post("/Account/Logout", async ({ request }) => {
        posted = new URLSearchParams(await request.text());
        return new HttpResponse(null, { status: 302, headers: { Location: "/Account/Login" } });
      }),
    );
    renderWithProviders(<App />);

    await userEvent.click(screen.getByRole("button", { name: "Sign out" }));

    await vi.waitFor(() => expect(assign).toHaveBeenCalledWith("/Account/Login"));
    expect(posted?.get("__RequestVerificationToken")).toBe("test-csrf-token");
  });

  it("says so when signing out fails, and stays", async () => {
    const assign = vi.fn();
    vi.stubGlobal("location", { ...window.location, assign });
    const consoleError = vi.spyOn(console, "error").mockImplementation(() => {});
    server.use(http.post("/Account/Logout", () => new HttpResponse(null, { status: 400 })));
    renderWithProviders(<App />);

    await userEvent.click(screen.getByRole("button", { name: "Sign out" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Signing out failed. Please try again.");
    expect(screen.getByRole("button", { name: "Sign out" })).toBeEnabled();
    expect(assign).not.toHaveBeenCalled();
    consoleError.mockRestore();
  });
});
