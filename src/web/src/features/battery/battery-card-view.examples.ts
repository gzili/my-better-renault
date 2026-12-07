import type { BatteryCardViewProps, BatteryStatus } from "@/features/battery/battery-card-view";

export const EXAMPLE_NOW = new Date("2026-12-01T07:00:00Z");

const secondsAgo = (seconds: number) => new Date(EXAMPLE_NOW.getTime() - seconds * 1000);

const reported: BatteryStatus = {
  batteryLevel: 85,
  rangeKm: 241.7,
  lastUpdateTime: secondsAgo(4 * 60).toISOString(),
};

const checkedAt = secondsAgo(30);

type Example = Omit<BatteryCardViewProps, "onRetry">;

/** One entry per UX state; shared by the stories and the view tests. */
export const batteryCardExamples = {
  loading: { status: { kind: "loading" }, now: EXAMPLE_NOW },
  loaded: { status: { kind: "loaded", status: reported, checkedAt }, now: EXAMPLE_NOW },
  missingValues: {
    status: { kind: "loaded", status: { ...reported, batteryLevel: null, rangeKm: null }, checkedAt },
    now: EXAMPLE_NOW,
  },
  missingTimestamp: {
    status: { kind: "loaded", status: { ...reported, lastUpdateTime: null }, checkedAt },
    now: EXAMPLE_NOW,
  },
  noStatus: { status: { kind: "error", code: "upstream_error", retrying: false }, now: EXAMPLE_NOW },
  noStatusRetrying: { status: { kind: "error", code: "upstream_error", retrying: true }, now: EXAMPLE_NOW },
  lastCheckFailed: {
    status: {
      kind: "loaded",
      status: reported,
      checkedAt: secondsAgo(6 * 60),
      refreshError: "upstream_timeout",
    },
    now: EXAMPLE_NOW,
  },
} satisfies Record<string, Example>;
