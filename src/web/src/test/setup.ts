import "@testing-library/jest-dom/vitest";

import * as axeMatchers from "vitest-axe/matchers";

import { server } from "@/test/msw-server";

expect.extend(axeMatchers);

// jsdom lacks pointer capture; vaul's Drawer calls it on every pointerdown inside the sheet.
Object.assign(Element.prototype, {
  setPointerCapture: () => {},
  releasePointerCapture: () => {},
  hasPointerCapture: () => false,
});

beforeAll(() => {
  server.listen({ onUnhandledFrame: "error" });
});
afterEach(() => {
  server.resetHandlers();
});
afterAll(() => {
  server.close();
});
