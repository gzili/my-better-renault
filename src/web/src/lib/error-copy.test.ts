import { ApiError } from "@/api/api-error";
import { toDisplayErrorCode } from "@/lib/error-copy";

describe("toDisplayErrorCode", () => {
  it.each([
    "busy",
    "rate_limited",
    "upstream_error",
    "unexpected_response",
    "upstream_timeout",
    "validation",
    "not_found",
    "internal",
    "unknown",
  ] as const)("shows %s as itself", (code) => {
    expect(toDisplayErrorCode(new ApiError(503, code))).toBe(code);
  });

  it.each(["renault_not_configured", "auth_required"] as const)("never shows blocking %s", (code) => {
    expect(toDisplayErrorCode(new ApiError(503, code))).toBeNull();
  });

  it("shows a request that got no response as network", () => {
    expect(toDisplayErrorCode(new TypeError("Failed to fetch"))).toBe("network");
  });
});
