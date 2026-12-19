import { http, HttpResponse, type HttpResponseResolver } from "msw";

import type { ApiErrorCode } from "@/api/api-error";
import type { BatteryLevels } from "@/features/battery/battery-levels";
import type { BatteryStatus } from "@/features/battery/battery-overview-view";
import type { HvacStatus } from "@/features/hvac/hvac-status";

/** What the backend returns for tests/fixtures/kamereon/hvac-status.on.json (HvacStatusMappingTests). */
export const HVAC_STATUS_ON: HvacStatus = {
  state: "on",
  lastUpdateTime: "2026-12-01T06:24:22Z",
  internalTemperature: -5,
  socThreshold: 15,
};

/** What the backend returns for tests/fixtures/kamereon/hvac-status.off.json (HvacStatusMappingTests). */
export const HVAC_STATUS_OFF: HvacStatus = {
  state: "off",
  lastUpdateTime: "2026-11-30T14:06:31Z",
  internalTemperature: -4,
  socThreshold: 15,
};

/** What the backend returns for tests/fixtures/kamereon/battery-status.unplugged.json (BatteryStatusMappingTests). */
export const BATTERY_STATUS: BatteryStatus = {
  batteryLevel: 85,
  rangeKm: 241,
  lastUpdateTime: "2026-11-30T14:42:22Z",
  chargeState: "unplugged",
  chargeTimeRemaining: null,
};

/** What the backend returns for tests/fixtures/kamereon/soc-levels.json (BatteryLevelsMappingTests). */
export const BATTERY_LEVELS: BatteryLevels = {
  reserveLevel: 15,
  chargeLimit: 80,
  lastUpdateTime: "2026-12-07T20:31:44Z",
};

const STATUS_BY_CODE: Record<ApiErrorCode, number> = {
  renault_not_configured: 503,
  auth_required: 503,
  busy: 503,
  rate_limited: 429,
  upstream_error: 502,
  unexpected_response: 502,
  upstream_timeout: 504,
  validation: 400,
  not_found: 404,
  internal: 500,
};

/** Our ProblemDetails shape (docs/architecture.md#errors). */
export function problem(code: ApiErrorCode) {
  const status = STATUS_BY_CODE[code];
  return HttpResponse.json(
    { title: code, status, code },
    { status, headers: { "Content-Type": "application/problem+json" } },
  );
}

export function hvacStatusHandler(resolver: HttpResponseResolver, options?: { once: boolean }) {
  return http.get("/api/hvac/status", resolver, options);
}

export function batteryStatusHandler(resolver: HttpResponseResolver, options?: { once: boolean }) {
  return http.get("/api/battery/status", resolver, options);
}

export function batteryLevelsHandler(resolver: HttpResponseResolver, options?: { once: boolean }) {
  return http.get("/api/battery/levels", resolver, options);
}

export function setBatteryLevelsHandler(resolver: HttpResponseResolver, options?: { once: boolean }) {
  return http.put("/api/battery/levels", resolver, options);
}

export function hvacStartHandler(resolver: HttpResponseResolver, options?: { once: boolean }) {
  return http.post("/api/hvac/start", resolver, options);
}

export function hvacStopHandler(resolver: HttpResponseResolver, options?: { once: boolean }) {
  return http.post("/api/hvac/stop", resolver, options);
}

/** Renault accepted the command (`202`, no body). */
export function accepted() {
  return new HttpResponse(null, { status: 202 });
}

/** Resolves a handler on demand, to observe what the page shows while a request is in flight. */
export function deferred() {
  let release: () => void = () => undefined;
  const promise = new Promise<void>((resolve) => {
    release = resolve;
  });
  return { promise, release };
}
