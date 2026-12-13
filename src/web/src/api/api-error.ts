/** Stable ProblemDetails `code` values (see the error contract in docs/architecture.md). */
export const API_ERROR_CODES = [
  "renault_not_configured",
  "auth_required",
  "busy",
  "rate_limited",
  "upstream_error",
  "unexpected_response",
  "upstream_timeout",
  "validation",
  "not_found",
  "internal",
] as const;

export type ApiErrorCode = (typeof API_ERROR_CODES)[number];

/** An error response from our API. `code` is `"unknown"` when the body carries no known code. */
export class ApiError extends Error {
  readonly status: number;
  readonly code: ApiErrorCode | "unknown";

  constructor(status: number, code: ApiErrorCode | "unknown", message?: string) {
    super(message ?? `API error ${status} (${code})`);
    this.name = "ApiError";
    this.status = status;
    this.code = code;
  }
}

export function isApiErrorCode(value: unknown): value is ApiErrorCode {
  return typeof value === "string" && (API_ERROR_CODES as readonly string[]).includes(value);
}

/** Codes that replace the page with the blocked screen; views never render them. */
export type BlockingErrorCode = Extract<ApiErrorCode, "renault_not_configured" | "auth_required">;

export function isBlockingError(error: unknown): error is ApiError & { code: BlockingErrorCode } {
  return (
    error instanceof ApiError && (error.code === "renault_not_configured" || error.code === "auth_required")
  );
}
