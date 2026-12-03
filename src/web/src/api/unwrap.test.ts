import { ApiError } from "@/api/api-error";
import { unwrap } from "@/api/unwrap";

function ok<T>(data: T, status = 200) {
  return Promise.resolve({ data, response: new Response(null, { status }) });
}

function fail(error: unknown, status: number) {
  return Promise.resolve({ error, response: new Response(null, { status }) });
}

describe("unwrap", () => {
  it("returns data for successful responses", async () => {
    await expect(unwrap(ok({ state: "on" }))).resolves.toEqual({ state: "on" });
  });

  it("returns undefined for bodiless successful responses", async () => {
    await expect(unwrap(ok(undefined, 202))).resolves.toBeUndefined();
  });

  it("throws ApiError with the ProblemDetails code and status", async () => {
    const error = await unwrap(
      fail({ status: 503, title: "Login required", code: "auth_required" }, 503),
    ).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ status: 503, code: "auth_required", message: "Login required" });
  });

  it.each([
    ["an unknown code", { code: "something_new" }],
    ["no code", { title: "Bad Gateway" }],
    ["a non-JSON body", "<html>Bad Gateway</html>"],
  ])("uses the unknown code for %s", async (_, body) => {
    const error = await unwrap(fail(body, 502)).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ status: 502, code: "unknown" });
  });
});
