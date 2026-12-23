import type { BatteryOverviewViewProps, BatteryStatus } from "@/features/battery/battery-overview-view";

export const EXAMPLE_NOW = new Date("2026-12-01T07:00:00Z");

const secondsAgo = (seconds: number) => new Date(EXAMPLE_NOW.getTime() - seconds * 1000);

const reported: BatteryStatus = {
  batteryLevel: 85,
  rangeKm: 241.7,
  lastUpdateTime: secondsAgo(4 * 60).toISOString(),
  chargeState: "unplugged",
  chargeTimeRemaining: null,
};

const checkedAt = secondsAgo(30);

type Example = Omit<BatteryOverviewViewProps, "onRetry">;

const loadedWith = (charge: Pick<BatteryStatus, "chargeState" | "chargeTimeRemaining">) =>
  ({
    status: { kind: "loaded", data: { ...reported, ...charge }, checkedAt },
    now: EXAMPLE_NOW,
  }) satisfies Example;

/** One entry per UX state; shared by the stories and the view tests. */
export const batteryOverviewExamples = {
  loading: { status: { kind: "loading" }, now: EXAMPLE_NOW },
  loaded: { status: { kind: "loaded", data: reported, checkedAt }, now: EXAMPLE_NOW },
  charging: loadedWith({
    chargeState: "charging",
    chargeTimeRemaining: { minutes: 85, reportedAt: secondsAgo(4 * 60).toISOString() },
  }),
  chargingNoTimeLeft: loadedWith({ chargeState: "charging", chargeTimeRemaining: null }),
  scheduled: loadedWith({ chargeState: "scheduled", chargeTimeRemaining: null }),
  waitingForPower: loadedWith({ chargeState: "waitingForPower", chargeTimeRemaining: null }),
  notCharging: loadedWith({ chargeState: "notCharging", chargeTimeRemaining: null }),
  complete: loadedWith({ chargeState: "complete", chargeTimeRemaining: null }),
  problem: loadedWith({ chargeState: "problem", chargeTimeRemaining: null }),
  unknown: loadedWith({ chargeState: "unknown", chargeTimeRemaining: null }),
  noStatus: { status: { kind: "error", code: "upstream_error", retrying: false }, now: EXAMPLE_NOW },
  noStatusRetrying: { status: { kind: "error", code: "upstream_error", retrying: true }, now: EXAMPLE_NOW },
  lastCheckFailed: {
    status: {
      kind: "loaded",
      data: reported,
      checkedAt: secondsAgo(6 * 60),
      refreshError: "upstream_timeout",
    },
    now: EXAMPLE_NOW,
  },
} satisfies Record<string, Example>;
