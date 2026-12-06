import { QueryClient } from "@tanstack/react-query";
import { ApiError } from "./client";

// No retries for client errors (4xx); retry other failures once.
const retryOnce = (failureCount: number, error: Error) =>
  !(error instanceof ApiError && error.status >= 400 && error.status < 500) && failureCount < 1;

/**
 * The app's query cache. Queries and writes run even when the browser says it is offline: a read then answers
 * from the offline copy, and a write fails at once and says so, instead of both waiting for a network.
 */
export function createQueryClient({ retry = true }: { retry?: boolean } = {}): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: { networkMode: "always", retry: retry ? retryOnce : false },
      mutations: { networkMode: "always" },
    },
  });
}
