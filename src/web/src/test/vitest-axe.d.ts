// vitest-axe 0.1 only augments the legacy global `Vi` namespace; register its matcher with Vitest's types.
import "vitest";

import type { AxeMatchers } from "vitest-axe/matchers";

declare module "vitest" {
  // eslint-disable-next-line @typescript-eslint/no-empty-object-type -- interface merging
  interface Assertion extends AxeMatchers {}
  // eslint-disable-next-line @typescript-eslint/no-empty-object-type -- interface merging
  interface AsymmetricMatchersContaining extends AxeMatchers {}
}
