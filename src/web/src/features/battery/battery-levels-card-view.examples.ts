import type { StatusView } from "@/components/status-view";
import type { BatteryLevels } from "@/features/battery/battery-levels";
import type { BatteryLevelsCardViewProps } from "@/features/battery/battery-levels-card-view";

export const EXAMPLE_NOW = new Date("2026-12-19T07:00:00Z");

const secondsAgo = (seconds: number) => new Date(EXAMPLE_NOW.getTime() - seconds * 1000);

const reported: BatteryLevels = {
  reserveLevel: 15,
  chargeLimit: 80,
  lastUpdateTime: secondsAgo(12 * 24 * 60 * 60).toISOString(),
};
const loaded = (levels: Partial<BatteryLevels> = {}) =>
  ({
    kind: "loaded",
    status: { ...reported, ...levels },
    checkedAt: secondsAgo(2 * 60),
  }) satisfies StatusView<BatteryLevels>;

const command = { reserveLevel: 15, chargeLimit: 90 };
const defaultEdits = { chargeLimit: 90 };

type Example = Omit<BatteryLevelsCardViewProps, "onSave" | "onRetry">;

/** One entry per UX state; shared by the stories and the view tests. */
export const batteryLevelsCardExamples = {
  loading: { status: { kind: "loading" }, phase: { kind: "idle" }, now: EXAMPLE_NOW },
  unchanged: { status: loaded(), phase: { kind: "idle" }, now: EXAMPLE_NOW },
  edited: { status: loaded(), phase: { kind: "idle" }, now: EXAMPLE_NOW, defaultEdits },
  editedOtherLevelReported: {
    status: loaded({ reserveLevel: 30 }),
    phase: { kind: "idle" },
    now: EXAMPLE_NOW,
    defaultEdits,
  },
  sending: { status: loaded(), phase: { kind: "sending", command }, now: EXAMPLE_NOW, defaultEdits },
  confirming: { status: loaded(), phase: { kind: "confirming", command }, now: EXAMPLE_NOW, defaultEdits },
  confirmed: {
    status: loaded({ chargeLimit: 90, lastUpdateTime: secondsAgo(10).toISOString() }),
    phase: { kind: "confirmed", command },
    now: EXAMPLE_NOW,
  },
  unconfirmed: { status: loaded(), phase: { kind: "unconfirmed", command }, now: EXAMPLE_NOW, defaultEdits },
  failed: {
    status: loaded(),
    phase: { kind: "failed", command, code: "busy" },
    now: EXAMPLE_NOW,
    defaultEdits,
  },
  lastCheckFailed: {
    status: { ...loaded(), refreshError: "upstream_timeout" },
    phase: { kind: "idle" },
    now: EXAMPLE_NOW,
  },
  noLevels: {
    status: { kind: "error", code: "upstream_error", retrying: false },
    phase: { kind: "idle" },
    now: EXAMPLE_NOW,
  },
  noLevelsRetrying: {
    status: { kind: "error", code: "upstream_error", retrying: true },
    phase: { kind: "idle" },
    now: EXAMPLE_NOW,
  },
} satisfies Record<string, Example>;
