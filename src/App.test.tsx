import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import App from "./App";
import { renderWithProviders } from "./test/render";

describe("App", () => {
  it("answers an unknown path with a page-not-found screen that links home", () => {
    renderWithProviders(<App />, { route: "/no-such-page" });

    expect(screen.getByRole("heading", { name: "Page not found" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Back to home" })).toHaveAttribute("href", "/");
  });
});
