// Wire types of the JSON API. Property names match the server's contracts (server/MyGroceries.Api/Api/Contracts).

/** The signed-in account. */
export interface Me {
  email: string;
}

/** How a Product's Unit price is counted. Fixed when the Product is created. */
export type Measure = "Weight" | "Volume" | "Count";

/** One brand and size of a Product. `packageSize` is in the Product's base unit (kg, L or each). */
export interface Item {
  id: number;
  productId: number;
  name: string;
  brand: string | null;
  packageSize: number;
}

export interface Product {
  id: number;
  name: string;
  measure: Measure;
  items: Item[];
}

/** The body of an Item create or edit. */
export interface ItemInput {
  name: string;
  brand: string | null;
  packageSize: number;
}
