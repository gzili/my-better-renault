import type { components } from "@/api/schema";
import type { StatusView } from "@/components/status-view";

export type HvacStatus = components["schemas"]["HvacStatusResponse"];

export type HvacStatusView = StatusView<HvacStatus>;
