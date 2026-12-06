import { describe, expect, it } from "vitest";
import { tripFixture } from "../../test/receiptsApi";
import { myBudgetLink } from "./myBudgetLink";

const trip = tripFixture({ storeName: "Maxi Laurier", date: "2026-12-05", total: 8.21 });

describe("The My Budget link", () => {
  it("carries add, the total, the date, the category and the Store's name", () => {
    expect(myBudgetLink("https://budget.example.test", "Groceries", trip)).toBe(
      "https://budget.example.test/activity?add=1&amount=8.21&date=2026-12-05&category=Groceries&note=Maxi+Laurier",
    );
  });

  it("writes the amount with two decimals whatever the total", () => {
    expect(myBudgetLink("https://b.example.test", "", { ...trip, total: 12.5 })).toContain("amount=12.50");
    expect(myBudgetLink("https://b.example.test", "", { ...trip, total: 40 })).toContain("amount=40.00");
  });

  it("encodes a Store name with an ampersand, spaces and accents", () => {
    const link = myBudgetLink("https://b.example.test", "", { ...trip, storeName: "Épicerie Marché & Fils" });

    expect(link).toBe("https://b.example.test/activity?add=1&amount=8.21&date=2026-12-05&note=%C3%89picerie+March%C3%A9+%26+Fils");
    expect(new URL(link!).searchParams.get("note")).toBe("Épicerie Marché & Fils");
  });

  it("encodes the category", () => {
    const link = myBudgetLink("https://b.example.test", "Food & Drink/Épicerie", trip);

    expect(link).toContain("&category=Food+%26+Drink%2F%C3%89picerie&");
    expect(new URL(link!).searchParams.get("category")).toBe("Food & Drink/Épicerie");
  });

  it("leaves the category out when it is blank", () => {
    for (const category of ["", "   "]) {
      expect(new URL(myBudgetLink("https://b.example.test", category, trip)!).searchParams.has("category")).toBe(false);
    }
  });

  it("works from an address with or without a trailing slash, or with a sub-path", () => {
    const tail = "/activity?add=1&amount=8.21&date=2026-12-05&note=Maxi+Laurier";

    expect(myBudgetLink("https://b.example.test/", "", trip)).toBe(`https://b.example.test${tail}`);
    expect(myBudgetLink("https://b.example.test/money", "", trip)).toBe(`https://b.example.test/money${tail}`);
    expect(myBudgetLink("https://b.example.test/money/", "", trip)).toBe(`https://b.example.test/money${tail}`);
    expect(myBudgetLink("  http://192.0.2.7:8080  ", "", trip)).toBe(`http://192.0.2.7:8080${tail}`);
  });

  it("is absent without a usable address", () => {
    expect(myBudgetLink("", "Groceries", trip)).toBeNull();
    expect(myBudgetLink("   ", "Groceries", trip)).toBeNull();
    expect(myBudgetLink("not an address", "Groceries", trip)).toBeNull();
    expect(myBudgetLink("javascript:alert(1)", "Groceries", trip)).toBeNull();
  });
});
