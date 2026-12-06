import type { CommandPhase, HvacAction } from "@/features/hvac/command-phase";
import type { HvacStatus } from "@/features/hvac/hvac-control-view";
import type { DisplayErrorCode } from "@/lib/error-copy";

/**
 * `baseline` is the shown status's `lastUpdateTime` when the command started, parsed; `null` when
 * it had none.
 */
interface InFlight {
  action: HvacAction;
  target: "on" | "off";
  baseline: number | null;
}

/** The HVAC command's lifecycle (docs/architecture.md#command-confirmation). */
export type CommandState =
  | { phase: "idle" }
  | ({ phase: "sending" } & InFlight)
  | ({ phase: "confirming" } & InFlight)
  | { phase: "confirmed"; action: HvacAction }
  | { phase: "unconfirmed"; action: HvacAction }
  | { phase: "failed"; action: HvacAction; code: DisplayErrorCode };

export type CommandEvent =
  /** `lastUpdateTime` of the status shown when Start/Stop was tapped. */
  | { type: "started"; action: HvacAction; lastUpdateTime: string | null }
  | { type: "accepted" }
  /** `null` for a blocking code: the blocked screen replaces the page and the outcome is dropped. */
  | { type: "rejected"; code: DisplayErrorCode | null }
  /** Any successful HVAC status fetch: a poll, the refresh FAB or Retry. */
  | { type: "statusReceived"; status: HvacStatus }
  | { type: "windowElapsed" };

export const INITIAL_COMMAND_STATE: CommandState = { phase: "idle" };

export function commandReducer(state: CommandState, event: CommandEvent): CommandState {
  switch (event.type) {
    case "started":
      if (state.phase === "sending" || state.phase === "confirming") return state;
      return {
        phase: "sending",
        action: event.action,
        target: event.action === "start" ? "on" : "off",
        baseline: parseInstant(event.lastUpdateTime),
      };
    case "accepted":
      return state.phase === "sending" ? { ...state, phase: "confirming" } : state;
    case "rejected":
      if (state.phase !== "sending") return state;
      return event.code === null
        ? { phase: "idle" }
        : { phase: "failed", action: state.action, code: event.code };
    case "statusReceived":
      return onStatus(state, event.status);
    case "windowElapsed":
      return state.phase === "confirming" ? { phase: "unconfirmed", action: state.action } : state;
  }
}

function onStatus(state: CommandState, status: HvacStatus): CommandState {
  switch (state.phase) {
    case "idle":
    case "sending":
      return state;
    case "confirming":
      return confirms(state, status) ? { phase: "confirmed", action: state.action } : state;
    // Fresh data makes a resting phase's message obsolete.
    case "confirmed":
    case "unconfirmed":
    case "failed":
      return { phase: "idle" };
  }
}

/** The timestamp alone moves on any reported change, so the state must match the target too. */
function confirms(state: Extract<CommandState, { phase: "confirming" }>, status: HvacStatus): boolean {
  const reported = parseInstant(status.lastUpdateTime);
  if (reported === null || status.state !== state.target) return false;
  return state.baseline === null || reported > state.baseline;
}

function parseInstant(value: string | null): number | null {
  if (value === null) return null;
  const ms = Date.parse(value);
  return Number.isNaN(ms) ? null : ms;
}

export function toCommandPhase(state: CommandState): CommandPhase {
  switch (state.phase) {
    case "idle":
      return state;
    case "sending":
    case "confirming":
      return { phase: state.phase, action: state.action };
    case "confirmed":
    case "unconfirmed":
      return { phase: state.phase, action: state.action };
    case "failed":
      return state;
  }
}
