import type { ApiErrorCode, BlockingErrorCode } from "@/api/api-error";

/**
 * Every error a view can show: non-blocking API codes, `unknown` (a response without a known
 * code) and `network` (the request never got a response).
 */
export type DisplayErrorCode = Exclude<ApiErrorCode, BlockingErrorCode> | "unknown" | "network";

/** One statement per code, reused on every surface; the user decides what to do next. */
export function errorCopy(code: DisplayErrorCode): string {
  switch (code) {
    case "busy":
      return "The server is busy with another request.";
    case "rate_limited":
      return "Renault is limiting requests.";
    case "upstream_error":
    case "upstream_timeout":
      return "Couldn't reach the car through Renault.";
    case "network":
      return "Couldn't reach the server.";
    case "validation":
    case "not_found":
    case "internal":
    case "unknown":
      return "Server error.";
  }
}
