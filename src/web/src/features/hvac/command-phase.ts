import type { DisplayErrorCode } from "@/lib/error-copy";

export type HvacAction = "start" | "stop";

/**
 * What the HVAC button and card show about the current or last command, produced by `command-machine.ts`.
 * `confirmed`, `unconfirmed` and `failed` are resting phases.
 */
export type CommandPhase =
  | { phase: "idle" }
  | { phase: "sending"; action: HvacAction }
  | { phase: "confirming"; action: HvacAction }
  // Renders exactly like `idle`: the status already shows the new state.
  | { phase: "confirmed"; action: HvacAction }
  | { phase: "unconfirmed"; action: HvacAction }
  | { phase: "failed"; action: HvacAction; code: DisplayErrorCode };
