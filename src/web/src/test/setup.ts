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

// jsdom lacks ResizeObserver; Radix's Slider measures its thumb with it.
globalThis.ResizeObserver = class {
  observe() {}
  unobserve() {}
  disconnect() {}
};

beforeAll(() => {
  server.listen({ onUnhandledFrame: "error" });
});
afterEach(() => {
  server.resetHandlers();
});
afterAll(() => {
  server.close();
});
