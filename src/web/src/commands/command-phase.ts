import type { DisplayErrorCode } from "@/lib/error-copy";

/**
 * What the views show about the current or last command, produced by `command-machine.ts`.
 * `confirmed`, `unconfirmed` and `failed` are resting phases.
 */
export type CommandPhase<TCommand> =
  | { kind: "idle" }
  | { kind: "sending"; command: TCommand }
  | { kind: "confirming"; command: TCommand }
  // Renders exactly like `idle`: the status already shows what the command asked for.
  | { kind: "confirmed"; command: TCommand }
  | { kind: "unconfirmed"; command: TCommand }
  | { kind: "failed"; command: TCommand; code: DisplayErrorCode };

export function isInFlight<TCommand>(
  phase: CommandPhase<TCommand>,
): phase is CommandPhase<TCommand> & { kind: "sending" | "confirming" } {
  return phase.kind === "sending" || phase.kind === "confirming";
}
