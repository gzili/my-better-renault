import { MutationCache, QueryCache, QueryClient } from "@tanstack/react-query";

import { ApiError, isBlockingError, type ApiErrorCode, type BlockingErrorCode } from "@/api/api-error";

const RETRYABLE_CODES: ReadonlySet<ApiErrorCode> = new Set(["upstream_error", "upstream_timeout"]);

/** Queries retry at most once, and only for transient upstream failures. */
export function shouldRetryQuery(failureCount: number, error: unknown): boolean {
  return (
    failureCount < 1 &&
    error instanceof ApiError &&
    error.code !== "unknown" &&
    RETRYABLE_CODES.has(error.code)
  );
}

/**
 * Fetches happen only on explicit triggers (page load, refresh FAB, confirmation polling,
 * battery invalidation after a command) — see docs/architecture.md#frontend-data-fetching.
 */
export function createQueryClient({
  onBlocked,
}: {
  /** A blocking error from any query or mutation; the app replaces the page with the blocked screen. */
  onBlocked: (code: BlockingErrorCode) => void;
}): QueryClient {
  const onError = (error: unknown) => {
    if (isBlockingError(error)) onBlocked(error.code);
  };
  return new QueryClient({
    queryCache: new QueryCache({ onError }),
    mutationCache: new MutationCache({ onError }),
    defaultOptions: {
      queries: {
        staleTime: Infinity,
        refetchOnWindowFocus: false,
        refetchOnReconnect: false,
        retry: shouldRetryQuery,
      },
      mutations: {
        retry: false,
      },
    },
  });
}
