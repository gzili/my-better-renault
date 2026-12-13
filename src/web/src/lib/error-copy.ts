import { ApiError, type ApiErrorCode, type BlockingErrorCode } from "@/api/api-error";

/**
 * Every error a view can show: non-blocking API codes, `unknown` (a response without a known
 * code) and `network` (the request never got a response).
 */
export type DisplayErrorCode = Exclude<ApiErrorCode, BlockingErrorCode> | "unknown" | "network";

/**
 * What a view shows for a failed request. `null` for blocking codes: the blocked screen replaces
 * the page instead. Anything that isn't an `ApiError` means fetch itself rejected.
 */
export function toDisplayErrorCode(error: unknown): DisplayErrorCode | null {
  if (!(error instanceof ApiError)) return "network";
  const { code } = error;
  return code === "renault_not_configured" || code === "auth_required" ? null : code;
}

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
    case "unexpected_response":
      return "Unexpected response from Renault.";
    case "network":
      return "Couldn't reach the server.";
    case "validation":
    case "not_found":
    case "internal":
    case "unknown":
      return "Server error.";
  }
}
