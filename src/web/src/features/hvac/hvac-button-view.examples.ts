import type { HvacButtonViewProps } from "@/features/hvac/hvac-button-view";
import type { HvacStatus, HvacStatusView } from "@/features/hvac/hvac-status";

const CHECKED_AT = new Date("2026-12-01T06:59:30Z");

const loaded = (state: HvacStatus["state"]): HvacStatusView => ({
  kind: "loaded",
  status: { state, lastUpdateTime: "2026-12-01T06:56:00Z", internalTemperature: -5, socThreshold: 15 },
  checkedAt: CHECKED_AT,
});

type Example = Omit<HvacButtonViewProps, "onOpen">;

/** One entry per UX state; shared by the stories and the view tests. */
export const hvacButtonExamples = {
  loading: { status: { kind: "loading" }, phase: { kind: "idle" } },
  noStatus: {
    status: { kind: "error", code: "upstream_error", retrying: false },
    phase: { kind: "idle" },
  },
  inactive: { status: loaded("off"), phase: { kind: "idle" } },
  starting: {
    status: loaded("off"),
    phase: { kind: "sending", command: { action: "start", temperature: 21 } },
  },
  active: { status: loaded("on"), phase: { kind: "idle" } },
  stopping: { status: loaded("on"), phase: { kind: "confirming", command: { action: "stop" } } },
} satisfies Record<string, Example>;
