import createClient from "openapi-fetch";

import type { paths } from "@/api/schema";

/**
 * The only HTTP client. Typed by schema.d.ts (generated from the backend's openapi.json).
 * Always call it through `unwrap()`.
 */
export const api = createClient<paths>({
  baseUrl: globalThis.location.origin,
  // Looked up per request: openapi-fetch otherwise keeps the fetch from import time, which bypasses
  // MSW (it patches fetch after the tests' imports have run).
  // eslint-disable-next-line no-restricted-properties -- the one place that calls fetch.
  fetch: (request) => globalThis.fetch(request),
});
