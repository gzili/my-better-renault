import type { HvacControlViewProps, HvacStatus } from "@/features/hvac/hvac-control-view";

export const EXAMPLE_NOW = new Date("2026-12-01T07:00:00Z");

const secondsAgo = (seconds: number) => new Date(EXAMPLE_NOW.getTime() - seconds * 1000);

const off: HvacStatus = {
  state: "off",
  lastUpdateTime: secondsAgo(4 * 60).toISOString(),
  outsideTemperature: -5,
  socThreshold: 15,
};
const on: HvacStatus = { ...off, state: "on" };
const unknown: HvacStatus = { ...off, state: "unknown" };

const checkedAt = secondsAgo(30);

type Example = Omit<HvacControlViewProps, "onOpen" | "onRetry">;

/** One entry per UX state; shared by the stories and the view tests. */
export const hvacControlExamples = {
  loading: { status: { kind: "loading" }, command: { phase: "idle" }, now: EXAMPLE_NOW },
  off: { status: { kind: "loaded", status: off, checkedAt }, command: { phase: "idle" }, now: EXAMPLE_NOW },
  on: { status: { kind: "loaded", status: on, checkedAt }, command: { phase: "idle" }, now: EXAMPLE_NOW },
  offLongAgo: {
    status: {
      kind: "loaded",
      status: { ...off, lastUpdateTime: secondsAgo(2 * 24 * 3600 + 3600).toISOString() },
      checkedAt: secondsAgo(30 * 3600),
    },
    command: { phase: "idle" },
    now: EXAMPLE_NOW,
  },
  offMissingFields: {
    status: {
      kind: "loaded",
      status: { state: "off", lastUpdateTime: null, outsideTemperature: null, socThreshold: null },
      checkedAt,
    },
    command: { phase: "idle" },
    now: EXAMPLE_NOW,
  },
  unknown: {
    status: { kind: "loaded", status: unknown, checkedAt },
    command: { phase: "idle" },
    now: EXAMPLE_NOW,
  },
  noStatus: {
    status: { kind: "error", code: "upstream_error", retrying: false },
    command: { phase: "idle" },
    now: EXAMPLE_NOW,
  },
  noStatusRetrying: {
    status: { kind: "error", code: "upstream_error", retrying: true },
    command: { phase: "idle" },
    now: EXAMPLE_NOW,
  },
  onLastCheckFailed: {
    status: {
      kind: "loaded",
      status: on,
      checkedAt: secondsAgo(6 * 60),
      refreshError: "upstream_timeout",
    },
    command: { phase: "idle" },
    now: EXAMPLE_NOW,
  },
  sendingStart: {
    status: { kind: "loaded", status: off, checkedAt },
    command: { phase: "sending", action: "start" },
    now: EXAMPLE_NOW,
  },
  confirmingStop: {
    status: { kind: "loaded", status: on, checkedAt: secondsAgo(5) },
    command: { phase: "confirming", action: "stop" },
    now: EXAMPLE_NOW,
  },
  confirmingLastCheckFailed: {
    status: { kind: "loaded", status: off, checkedAt: secondsAgo(20), refreshError: "busy" },
    command: { phase: "confirming", action: "start" },
    now: EXAMPLE_NOW,
  },
  confirmedStart: {
    status: {
      kind: "loaded",
      status: { ...on, lastUpdateTime: secondsAgo(10).toISOString() },
      checkedAt: secondsAgo(5),
    },
    command: { phase: "confirmed", action: "start" },
    now: EXAMPLE_NOW,
  },
  unconfirmedStart: {
    status: { kind: "loaded", status: off, checkedAt: secondsAgo(2) },
    command: { phase: "unconfirmed", action: "start" },
    now: EXAMPLE_NOW,
  },
  unconfirmedNoThreshold: {
    status: { kind: "loaded", status: { ...off, socThreshold: null }, checkedAt: secondsAgo(2) },
    command: { phase: "unconfirmed", action: "start" },
    now: EXAMPLE_NOW,
  },
  unconfirmedUnknown: {
    status: { kind: "loaded", status: unknown, checkedAt: secondsAgo(2) },
    command: { phase: "unconfirmed", action: "stop" },
    now: EXAMPLE_NOW,
  },
  failedStartBusy: {
    status: { kind: "loaded", status: off, checkedAt },
    command: { phase: "failed", action: "start", code: "busy" },
    now: EXAMPLE_NOW,
  },
} satisfies Record<string, Example>;
