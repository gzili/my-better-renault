import type { UseQueryResult } from "@tanstack/react-query";

import { toDisplayErrorCode, type DisplayErrorCode } from "@/lib/error-copy";

/** What a status card shows for its query. `T` is the API response. */
export type StatusView<T> =
  | { kind: "loading" }
  /** The first load failed: there is no status to show. */
  | { kind: "error"; code: DisplayErrorCode; retrying: boolean }
  /** `checkedAt` is the last successful fetch; `refreshError` is set while the latest one failed. */
  | { kind: "loaded"; status: T; checkedAt: Date; refreshError?: DisplayErrorCode };

/** The failed check to report, whether or not there is a status to keep showing. */
export function checkError<T>(view: StatusView<T>): DisplayErrorCode | undefined {
  switch (view.kind) {
    case "loading":
      return undefined;
    case "error":
      return view.code;
    case "loaded":
      return view.refreshError;
  }
}

/** A card shell's query as its view's status. `T | undefined`: openapi-fetch types a success body as possibly undefined. */
export function toStatusView<T>(query: UseQueryResult<T | undefined>): StatusView<T> {
  // TanStack keeps the last data when a refetch fails, so data and error can coexist.
  const code = query.isError ? toDisplayErrorCode(query.error) : null;
  if (query.data !== undefined) {
    return {
      kind: "loaded",
      status: query.data,
      checkedAt: new Date(query.dataUpdatedAt),
      refreshError: code ?? undefined,
    };
  }
  // A blocking code renders as loading for the one render before the blocked screen replaces the page.
  if (code === null) return { kind: "loading" };
  return { kind: "error", code, retrying: query.isFetching };
}
