import type { HvacCardViewProps } from "@/features/hvac/hvac-card-view";
import type { HvacStatus } from "@/features/hvac/hvac-status";

export const EXAMPLE_NOW = new Date("2026-12-01T07:00:00Z");

const secondsAgo = (seconds: number) => new Date(EXAMPLE_NOW.getTime() - seconds * 1000);

const off: HvacStatus = {
  state: "off",
  lastUpdateTime: secondsAgo(4 * 60).toISOString(),
  internalTemperature: -5,
  socThreshold: 15,
};
const on: HvacStatus = { ...off, state: "on" };

const checkedAt = secondsAgo(30);

type Example = Omit<HvacCardViewProps, "onRetry">;

/** One entry per UX state; shared by the stories and the view tests. */
export const hvacCardExamples = {
  loading: { status: { kind: "loading" }, phase: { kind: "idle" }, now: EXAMPLE_NOW },
  off: { status: { kind: "loaded", status: off, checkedAt }, phase: { kind: "idle" }, now: EXAMPLE_NOW },
  on: { status: { kind: "loaded", status: on, checkedAt }, phase: { kind: "idle" }, now: EXAMPLE_NOW },
  noStatus: {
    status: { kind: "error", code: "upstream_error", retrying: false },
    phase: { kind: "idle" },
    now: EXAMPLE_NOW,
  },
  noStatusRetrying: {
    status: { kind: "error", code: "upstream_error", retrying: true },
    phase: { kind: "idle" },
    now: EXAMPLE_NOW,
  },
  onLastCheckFailed: {
    status: {
      kind: "loaded",
      status: on,
      checkedAt: secondsAgo(6 * 60),
      refreshError: "upstream_timeout",
    },
    phase: { kind: "idle" },
    now: EXAMPLE_NOW,
  },
  sendingStart: {
    status: { kind: "loaded", status: off, checkedAt },
    phase: { kind: "sending", command: { action: "start", temperature: 21 } },
    now: EXAMPLE_NOW,
  },
  confirmingStop: {
    status: { kind: "loaded", status: on, checkedAt: secondsAgo(5) },
    phase: { kind: "confirming", command: { action: "stop" } },
    now: EXAMPLE_NOW,
  },
  confirmingLastCheckFailed: {
    status: { kind: "loaded", status: off, checkedAt: secondsAgo(20), refreshError: "busy" },
    phase: { kind: "confirming", command: { action: "start", temperature: 21 } },
    now: EXAMPLE_NOW,
  },
  confirmedStart: {
    status: {
      kind: "loaded",
      status: { ...on, lastUpdateTime: secondsAgo(10).toISOString() },
      checkedAt: secondsAgo(5),
    },
    phase: { kind: "confirmed", command: { action: "start", temperature: 21 } },
    now: EXAMPLE_NOW,
  },
  unconfirmedStart: {
    status: { kind: "loaded", status: off, checkedAt: secondsAgo(2) },
    phase: { kind: "unconfirmed", command: { action: "start", temperature: 21 } },
    now: EXAMPLE_NOW,
  },
  failedStartBusy: {
    status: { kind: "loaded", status: off, checkedAt },
    phase: { kind: "failed", command: { action: "start", temperature: 21 }, code: "busy" },
    now: EXAMPLE_NOW,
  },
} satisfies Record<string, Example>;
