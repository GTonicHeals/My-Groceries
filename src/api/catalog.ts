import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./client";
import { readProduct, readProducts } from "../features/offline/dataLayer";
import type { Item, ItemInput, Measure, Product } from "./types";

const PRODUCTS = ["products"] as const;

/**
 * The account's Products with their Items; with `search`, only those whose name or an Item's name or brand
 * matches. From the offline copy when the server can't be reached, like every read of the offline data.
 */
export function useProducts(search: string) {
  const q = search.trim();
  return useQuery({
    queryKey: [...PRODUCTS, "list", q],
    queryFn: () => readProducts(q),
    placeholderData: keepPreviousData,
  });
}

export function useProduct(id: number, enabled = true) {
  return useQuery({ queryKey: [...PRODUCTS, id], queryFn: () => readProduct(id), enabled });
}

/** A mutation that refreshes every Product list and page afterwards. */
function useCatalogMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () =>
      // A Sighting's Unit price follows its Item's size, so the price histories are stale too.
      Promise.all([queryClient.invalidateQueries({ queryKey: PRODUCTS }), queryClient.invalidateQueries({ queryKey: ["sightings"] })]),
  });
}

export const useCreateProduct = () =>
  useCatalogMutation((v: { name: string; measure: Measure }) => api<Product>("/products", { method: "POST", body: v }));

export const useRenameProduct = (id: number) =>
  useCatalogMutation((name: string) => api<Product>(`/products/${id}`, { method: "PUT", body: { name } }));

export const useDeleteProduct = (id: number) =>
  useCatalogMutation(() => api<void>(`/products/${id}`, { method: "DELETE" }));

export const useAddItem = (productId: number) =>
  useCatalogMutation((item: ItemInput) => api<Item>(`/products/${productId}/items`, { method: "POST", body: item }));

export const useUpdateItem = () =>
  useCatalogMutation((v: { id: number; item: ItemInput }) => api<Item>(`/items/${v.id}`, { method: "PUT", body: v.item }));

/** Moves an Item, with its Sightings, to another Product. */
export const useMoveItem = () =>
  useCatalogMutation((v: { id: number; productId: number }) =>
    api<Item>(`/items/${v.id}/move`, { method: "POST", body: { productId: v.productId } }),
  );

export const useDeleteItem = () =>
  useCatalogMutation((id: number) => api<void>(`/items/${id}`, { method: "DELETE" }));
