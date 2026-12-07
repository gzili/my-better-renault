import { HttpResponse } from "msw";
import { setupServer } from "msw/node";

import { BATTERY_STATUS, batteryStatusHandler } from "@/test/api-handlers";

/**
 * Network-level API mocks. Tests add handlers with `server.use(...)`, built from tests/fixtures shapes.
 * Battery has a default (kept across `resetHandlers`): the HVAC control reads it too, so every HVAC
 * test would otherwise need it. Tests about battery override it.
 */
export const server = setupServer(batteryStatusHandler(() => HttpResponse.json(BATTERY_STATUS)));
