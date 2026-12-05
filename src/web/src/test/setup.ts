import "@testing-library/jest-dom/vitest";

import * as axeMatchers from "vitest-axe/matchers";

import { server } from "@/test/msw-server";

expect.extend(axeMatchers);

beforeAll(() => {
  server.listen({ onUnhandledFrame: "error" });
});
afterEach(() => {
  server.resetHandlers();
});
afterAll(() => {
  server.close();
});
