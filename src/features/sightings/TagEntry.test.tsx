import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { delay, http, HttpResponse } from "msw";
import { describe, expect, it } from "vitest";
import App from "../../App";
import type { CutOffs } from "../../api/types";
import { catalogApi, itemFixture, productFixture } from "../../test/catalogApi";
import { cutOffsFixture, cutOffsHandler } from "../../test/cutOffsApi";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";
import { sightingFixture, sightingsApi, storeFixture } from "../../test/sightingsApi";

// Tags as they are printed: per-weight prices, Conditions and the claimed regular price. The arithmetic is the
// server's and is tested at the API; these tests check what the user can enter and sees.

const products = () => [
  productFixture({
    id: 1,
    name: "2% milk",
    measure: "Volume",
    items: [itemFixture({ id: 11, productId: 1, name: "Natrel 2% milk 2 L", packageSize: 2 })],
  }),
  productFixture({
    id: 2,
    name: "Chicken thighs",
    measure: "Weight",
    items: [itemFixture({ id: 21, productId: 2, name: "Chicken thighs bulk", brand: null, soldAs: "Weight", packageSize: 0.5 })],
  }),
  productFixture({
    id: 3,
    name: "Eggs",
    measure: "Count",
    items: [itemFixture({ id: 31, productId: 3, name: "Eggs 12", brand: null, soldAs: "Count", packageSize: 12 })],
  }),
];

function setUp(cutOffs: Partial<CutOffs> = {}, sightings = [] as ReturnType<typeof sightingFixture>[]) {
  const catalog = catalogApi(products());
  const api = sightingsApi({ products: catalog.products, stores: [storeFixture({ id: 1, name: "Maxi Laurier" })], sightings });
  server.use(...catalog.handlers, ...api.handlers, cutOffsHandler(cutOffsFixture(cutOffs)));
  return api;
}

async function pickItem(search: string, name: RegExp) {
  const find = await screen.findByLabelText("Find an Item");
  await userEvent.clear(find);
  await userEvent.type(find, search);
  await userEvent.click(await screen.findByRole("button", { name }));
  await userEvent.selectOptions(await screen.findByLabelText("Store"), "Maxi Laurier");
}

const type = (label: string, text: string) => userEvent.type(screen.getByLabelText(label), text);
const verdict = () => screen.findByRole("region", { name: "Verdict" });
const save = () => userEvent.click(screen.getByRole("button", { name: "Save" }));

// Cut-offs per kg for the chicken: Best price 8, Deal below 9, Typical 10.
const perKg: Partial<CutOffs> = {
  bestPriceAtOrBelow: 8,
  dealBelow: 9,
  typicalPrice: 10,
  plausibleRange: { low: 3, high: 30 },
  bestPriceSeenAt: { storeName: "IGA", date: "2026-11-20" },
};

describe("Per-weight tags", () => {
  it("enters a per-lb tag as printed and gets the Unit price per kg, with no arithmetic by the user", async () => {
    const api = setUp(perKg);
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("chicken", /^Chicken thighs bulk/);

    await type("Price on the tag", "3.99");
    await userEvent.selectOptions(screen.getByLabelText("Price per"), "lb");

    const shown = await verdict();
    expect(shown).toHaveTextContent("Unit price $8.7964 / kg"); // 3.99 / 0.45359237 kg
    expect(shown).toHaveTextContent("Deal");
    await save();
    expect(await screen.findByRole("status")).toHaveTextContent("Saved Chicken thighs bulk at Maxi Laurier: $3.99 / lb ($8.7964 / kg)");
    expect(api.requests[0].body).toMatchObject({ price: 3.99, basis: "Lb", isSpecial: false, condition: null });
  });

  it("offers only the units that fit the Product's Measure", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/record" });
    const unitsFor = () => within(screen.getByLabelText("Price per")).getAllByRole("option").map((o) => o.textContent);

    expect(unitsFor()).toEqual(["package"]); // no Item yet

    await pickItem("chicken", /^Chicken thighs bulk/);
    expect(unitsFor()).toEqual(["package", "kg", "g", "lb", "oz"]);

    await userEvent.click(screen.getByRole("button", { name: "Change Item" }));
    await pickItem("milk", /^Natrel 2% milk 2 L/);
    expect(unitsFor()).toEqual(["package", "L", "mL", "fl oz"]);
  });

  it("goes back to per package when the Item changes to one the unit does not fit", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("chicken", /^Chicken thighs bulk/);
    await userEvent.selectOptions(screen.getByLabelText("Price per"), "lb");

    await userEvent.click(screen.getByRole("button", { name: "Change Item" }));
    await pickItem("eggs", /^Eggs 12/);

    expect(screen.getByLabelText("Price per")).toHaveValue("Package");
  });
});

describe("Conditions", () => {
  it("records a MultiBuy as printed and uses the total divided by the quantity for the Unit price", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);

    await type("Price on the tag", "5");
    await userEvent.click(screen.getByLabelText("Special"));
    await userEvent.selectOptions(screen.getByLabelText("Condition"), "MultiBuy");
    await type("Quantity to buy", "2");

    const shown = await verdict();
    expect(shown).toHaveTextContent("Unit price $1.25 / L"); // (5 / 2) / 2 L
    expect(shown).toHaveTextContent("Condition: 2 for $5"); // the reminder, worded from the values
    await save();
    expect(await screen.findByRole("status")).toHaveTextContent("Saved Natrel 2% milk 2 L at Maxi Laurier: $5.00 ($1.25 / L)");
    expect(api.requests[0].body).toMatchObject({
      price: 5,
      basis: "Package",
      isSpecial: true,
      condition: { kind: "MultiBuy", quantity: 2, text: "" },
    });
  });

  it("shows the Condition wording the user typed in the Verdict", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);
    await type("Price on the tag", "5");
    await userEvent.click(screen.getByLabelText("Special"));
    await userEvent.selectOptions(screen.getByLabelText("Condition"), "MultiBuy");
    await type("Quantity to buy", "2");
    await type("Condition wording", "2 for $5, limit 4");

    expect(await verdict()).toHaveTextContent("Condition: 2 for $5, limit 4");
  });

  it("records a Member price and reminds the user of it", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);

    await type("Price on the tag", "4");
    await userEvent.click(screen.getByLabelText("Special"));
    await userEvent.selectOptions(screen.getByLabelText("Condition"), "Member");

    const shown = await verdict();
    expect(shown).toHaveTextContent("Unit price $2.00 / L");
    expect(shown).toHaveTextContent("Condition: Member price");
    expect(screen.queryByLabelText("Quantity to buy")).not.toBeInTheDocument();
    await save();
    await screen.findByRole("status");
    expect(api.requests[0].body).toMatchObject({ price: 4, isSpecial: true, condition: { kind: "Member", quantity: null } });
  });

  it("keeps a MultiBuy per package and needs a whole quantity of two or more", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("chicken", /^Chicken thighs bulk/);
    await userEvent.selectOptions(screen.getByLabelText("Price per"), "kg");
    await type("Price on the tag", "9");
    await userEvent.click(screen.getByLabelText("Special"));
    await userEvent.selectOptions(screen.getByLabelText("Condition"), "MultiBuy");

    expect(screen.getByLabelText("Price per")).toBeDisabled();
    expect(screen.getByLabelText("Price per")).toHaveValue("Package");
    await type("Quantity to buy", "1");
    await save();

    expect(await screen.findByRole("alert")).toHaveTextContent("Enter how many a MultiBuy needs, a whole number from 2.");
    expect(api.requests).toEqual([]);
  });

  it("sends no Condition or regular price once Special is unchecked", async () => {
    const api = setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);
    await type("Price on the tag", "4");
    await userEvent.click(screen.getByLabelText("Special"));
    await userEvent.selectOptions(screen.getByLabelText("Condition"), "Member");
    await type("Regular price on the tag (optional)", "6");
    await userEvent.click(screen.getByLabelText("Special"));

    await save();

    await screen.findByRole("status");
    expect(api.requests[0].body).toMatchObject({ isSpecial: false, condition: null, claimedRegularPrice: null });
  });
});

describe("The claimed regular price", () => {
  it("shows what the store says next to what the user's history says, and does not change the Verdict", async () => {
    const api = setUp(perKg);
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("chicken", /^Chicken thighs bulk/);
    await type("Price on the tag", "3.99");
    await userEvent.selectOptions(screen.getByLabelText("Price per"), "lb");
    await userEvent.click(screen.getByLabelText("Special"));

    await type("Regular price on the tag (optional)", "5.69");

    const shown = await verdict();
    expect(shown).toHaveTextContent("Store says save 30%, your history says 12%"); // (5.69-3.99)/5.69; (10-8.7964)/10
    expect(shown).toHaveTextContent("Deal"); // decided by the Unit price against the cut-offs alone
    await save();
    await screen.findByRole("status");
    expect(api.requests[0].body).toMatchObject({ basis: "Lb", isSpecial: true, claimedRegularPrice: 5.69 });
  });

  it("compares a MultiBuy's regular price with the effective price per package", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);
    await type("Price on the tag", "5");
    await userEvent.click(screen.getByLabelText("Special"));
    await userEvent.selectOptions(screen.getByLabelText("Condition"), "MultiBuy");
    await type("Quantity to buy", "2");

    await type("Regular price on the tag (optional)", "3.5");

    // 2.50 effective per package against 3.50 regular; 1.25 / L against a Typical price of 3.
    expect(await verdict()).toHaveTextContent("Store says save 29%, your history says 58%");
  });

  it("leaves out what the history says without a Typical price", async () => {
    setUp({ status: "NotEnoughHistory", sightingCount: 0, typicalPrice: null, bestPriceAtOrBelow: null, bestPriceSeenAt: null });
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);
    await type("Price on the tag", "4");
    await userEvent.click(screen.getByLabelText("Special"));

    await type("Regular price on the tag (optional)", "5");

    const shown = await verdict();
    expect(shown).toHaveTextContent("Store says save 20%");
    expect(shown).not.toHaveTextContent("your history says");
  });

  it("shows nothing about a regular price when none was entered", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);
    await type("Price on the tag", "4");
    await userEvent.click(screen.getByLabelText("Special"));

    expect(await verdict()).not.toHaveTextContent("Store says");
  });

  it("is not offered until the tag is a Special", async () => {
    setUp();
    renderWithProviders(<App />, { route: "/record" });

    expect(screen.queryByLabelText("Regular price on the tag (optional)")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Condition")).not.toBeInTheDocument();
  });
});

describe("When the cut-offs are not there", () => {
  it("says it is checking history while the cut-offs load, and still lets the price be saved", async () => {
    const api = setUp();
    server.use(
      http.get("/api/products/:id/cut-offs", async () => {
        await delay("infinite");
        return HttpResponse.json(cutOffsFixture());
      }),
    );
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);

    await type("Price on the tag", "500");

    expect(await screen.findByText("Checking history…")).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Verdict" })).not.toBeInTheDocument();
    await save();
    expect(await screen.findByRole("status")).toHaveTextContent("Saved Natrel 2% milk 2 L");
    expect(api.requests).toHaveLength(1);
  });

  it("says the Verdict is unavailable when the cut-offs fail, and still lets the price be saved", async () => {
    const api = setUp();
    server.use(http.get("/api/products/:id/cut-offs", () => new HttpResponse(null, { status: 500 })));
    renderWithProviders(<App />, { route: "/record" });
    await pickItem("milk", /^Natrel 2% milk 2 L/);

    await type("Price on the tag", "500"); // would be implausible with a Verdict to check against

    expect(await screen.findByText("Verdict unavailable")).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Verdict" })).not.toBeInTheDocument();
    await save();
    expect(await screen.findByRole("status")).toHaveTextContent("Saved Natrel 2% milk 2 L");
    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    expect(api.requests).toHaveLength(1);
  });
});

describe("Tags in the price history", () => {
  const history = () => [
    sightingFixture({
      id: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
      itemId: 21,
      date: "2026-12-01",
      price: 3.99,
      basis: "Lb",
      isSpecial: true,
      claimedRegularPrice: 5.69,
      condition: { kind: "Member", quantity: null, text: "Club card price" },
    }),
    sightingFixture({
      id: "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
      itemId: 21,
      date: "2026-11-01",
      price: 4,
      isSpecial: false,
    }),
  ];

  it("shows what the tag said: the unit it was priced per, its Condition and its regular price", async () => {
    setUp({}, history());
    renderWithProviders(<App />, { route: "/products/2" });

    const rows = within(await screen.findByRole("list", { name: "Price history" })).getAllByRole("listitem");

    expect(rows[0]).toHaveTextContent("$3.99 / lb");
    expect(rows[0]).toHaveTextContent("$8.7964 / kg");
    expect(rows[0]).toHaveTextContent("Club card price");
    expect(rows[0]).toHaveTextContent("regular $5.69 / lb");
    expect(rows[1]).toHaveTextContent("$4.00 · $8.00 / kg");
    expect(rows[1]).not.toHaveTextContent("regular");
  });

  it("edits the unit, Condition and regular price of a Sighting with the same fields as recording one", async () => {
    const api = setUp({}, history());
    renderWithProviders(<App />, { route: "/products/2" });
    const rows = within(await screen.findByRole("list", { name: "Price history" })).getAllByRole("listitem");

    await userEvent.click(within(rows[1]).getByRole("button", { name: "Edit" }));
    const form = screen.getByRole("form", { name: "Edit price" });
    await userEvent.selectOptions(within(form).getByLabelText("Price per"), "lb");
    await userEvent.click(within(form).getByLabelText("Special"));
    await userEvent.selectOptions(within(form).getByLabelText("Condition"), "Member");
    await userEvent.type(within(form).getByLabelText("Regular price on the tag (optional)"), "5");
    await userEvent.click(within(form).getByRole("button", { name: "Save" }));

    expect(await screen.findByText("$8.8185 / kg")).toBeInTheDocument(); // 4.00 / 0.45359237
    expect(api.requests).toEqual([
      {
        method: "PUT",
        path: "/sightings/bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
        body: {
          itemId: 21,
          storeId: 1,
          date: "2026-11-01",
          price: 4,
          basis: "Lb",
          isSpecial: true,
          condition: { kind: "Member", quantity: null, text: "" },
          claimedRegularPrice: 5,
        },
      },
    ]);
  });

  it("starts the edit form from the Sighting's own tag details", async () => {
    setUp({}, history());
    renderWithProviders(<App />, { route: "/products/2" });
    const rows = within(await screen.findByRole("list", { name: "Price history" })).getAllByRole("listitem");

    await userEvent.click(within(rows[0]).getByRole("button", { name: "Edit" }));

    const form = screen.getByRole("form", { name: "Edit price" });
    expect(within(form).getByLabelText("Price per")).toHaveValue("Lb");
    expect(within(form).getByLabelText("Condition")).toHaveValue("Member");
    expect(within(form).getByLabelText("Condition wording")).toHaveValue("Club card price");
    expect(within(form).getByLabelText("Regular price on the tag (optional)")).toHaveValue(5.69);
  });
});
