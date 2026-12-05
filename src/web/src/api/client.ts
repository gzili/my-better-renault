import createClient from "openapi-fetch";

import type { paths } from "@/api/schema";

/**
 * The only HTTP client. Typed by schema.d.ts (generated from the backend's openapi.json).
 * Always call it through `unwrap()`.
 */
export const api = createClient<paths>({ baseUrl: globalThis.location.origin });
