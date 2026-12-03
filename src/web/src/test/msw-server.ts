import { setupServer } from "msw/node";

/** Network-level API mocks. Tests add handlers with `server.use(...)`, built from tests/fixtures shapes. */
export const server = setupServer();
