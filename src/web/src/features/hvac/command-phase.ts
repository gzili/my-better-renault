import type { DisplayErrorCode } from "@/lib/error-copy";

export type HvacAction = "start" | "stop";

/**
 * What the HVAC control shows about the current or last command. M7's command machine produces
 * it. `confirmed`, `unconfirmed` and `failed` are resting phases: they return to `idle` when a new
 * command starts or a status fetch succeeds.
 */
export type CommandPhase =
  | { phase: "idle" }
  | { phase: "sending"; action: HvacAction }
  | { phase: "confirming"; action: HvacAction }
  // Renders exactly like `idle` (the status already shows the new state); it exists so the live
  // region can announce the confirmation, which an `idle` after page load must not.
  | { phase: "confirmed"; action: HvacAction }
  | { phase: "unconfirmed"; action: HvacAction }
  | { phase: "failed"; action: HvacAction; code: DisplayErrorCode };
