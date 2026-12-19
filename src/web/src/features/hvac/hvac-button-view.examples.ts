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
  loading: { status: { kind: "loading" }, command: { phase: "idle" } },
  noStatus: {
    status: { kind: "error", code: "upstream_error", retrying: false },
    command: { phase: "idle" },
  },
  inactive: { status: loaded("off"), command: { phase: "idle" } },
  starting: { status: loaded("off"), command: { phase: "sending", action: "start" } },
  active: { status: loaded("on"), command: { phase: "idle" } },
  stopping: { status: loaded("on"), command: { phase: "confirming", action: "stop" } },
} satisfies Record<string, Example>;
