import { ApiError } from "@/api/api-error";
import { shouldRetryQuery } from "@/app/query-client";

describe("shouldRetryQuery", () => {
  it.each(["upstream_error", "upstream_timeout"] as const)("retries %s once", (code) => {
    expect(shouldRetryQuery(0, new ApiError(502, code))).toBe(true);
    expect(shouldRetryQuery(1, new ApiError(502, code))).toBe(false);
  });

  it.each([
    "cli_unavailable",
    "auth_required",
    "rate_limited",
    "busy",
    "validation",
    "not_found",
    "internal",
    "unknown",
  ] as const)("never retries %s", (code) => {
    expect(shouldRetryQuery(0, new ApiError(503, code))).toBe(false);
  });

  it("never retries non-API errors", () => {
    expect(shouldRetryQuery(0, new TypeError("Failed to fetch"))).toBe(false);
  });
});
