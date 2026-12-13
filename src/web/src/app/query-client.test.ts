import { ApiError } from "@/api/api-error";
import { createQueryClient, shouldRetryQuery } from "@/app/query-client";

describe("shouldRetryQuery", () => {
  it.each(["upstream_error", "upstream_timeout"] as const)("retries %s once", (code) => {
    expect(shouldRetryQuery(0, new ApiError(502, code))).toBe(true);
    expect(shouldRetryQuery(1, new ApiError(502, code))).toBe(false);
  });

  it.each([
    "renault_not_configured",
    "auth_required",
    "rate_limited",
    "busy",
    "unexpected_response",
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

describe("createQueryClient", () => {
  async function failQuery(error: Error) {
    const onBlocked = vi.fn();
    const client = createQueryClient({ onBlocked });
    await client
      .query({ queryKey: ["test"], queryFn: () => Promise.reject(error), retry: false })
      .catch(() => undefined);
    return onBlocked;
  }

  async function failMutation(error: Error) {
    const onBlocked = vi.fn();
    const client = createQueryClient({ onBlocked });
    await client
      .getMutationCache()
      .build(client, { mutationFn: () => Promise.reject(error) })
      .execute(undefined)
      .catch(() => undefined);
    return onBlocked;
  }

  it.each(["renault_not_configured", "auth_required"] as const)(
    "blocks the app when a query fails with %s",
    async (code) => {
      expect(await failQuery(new ApiError(503, code))).toHaveBeenCalledWith(code);
    },
  );

  it.each(["renault_not_configured", "auth_required"] as const)(
    "blocks the app when a mutation fails with %s",
    async (code) => {
      expect(await failMutation(new ApiError(503, code))).toHaveBeenCalledWith(code);
    },
  );

  it.each([new ApiError(503, "busy"), new ApiError(500, "unknown"), new TypeError("Failed to fetch")])(
    "does not block the app for %s",
    async (error) => {
      expect(await failQuery(error)).not.toHaveBeenCalled();
      expect(await failMutation(error)).not.toHaveBeenCalled();
    },
  );
});
