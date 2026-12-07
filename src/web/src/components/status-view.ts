import type { DisplayErrorCode } from "@/lib/error-copy";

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
