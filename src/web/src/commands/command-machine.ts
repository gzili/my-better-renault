import type { CommandPhase } from "@/commands/command-phase";
import type { DisplayErrorCode } from "@/lib/error-copy";

/** The status a command is confirmed from. `lastUpdateTime` is the car's report time. */
export interface ReportedStatus {
  lastUpdateTime: string;
}

/**
 * Whether the status has the values the command asked for. Only half of the confirmation rule:
 * an old report can match too, so the machine also requires a newer timestamp.
 */
export type MatchesCommand<TCommand, TStatus> = (command: TCommand, status: TStatus) => boolean;

/** `baseline` is the shown status's `lastUpdateTime` when the command started, parsed. */
interface InFlight<TCommand> {
  command: TCommand;
  baseline: number;
}

/** A command's lifecycle (docs/architecture.md#command-confirmation). */
export type CommandState<TCommand> =
  | { kind: "idle" }
  | ({ kind: "sending" } & InFlight<TCommand>)
  | ({ kind: "confirming" } & InFlight<TCommand>)
  | { kind: "confirmed"; command: TCommand }
  | { kind: "unconfirmed"; command: TCommand }
  | { kind: "failed"; command: TCommand; code: DisplayErrorCode };

export type CommandEvent<TCommand, TStatus> =
  /** `lastUpdateTime` of the status shown when the command was sent. */
  | { type: "started"; command: TCommand; lastUpdateTime: string }
  | { type: "accepted" }
  /** `null` for a blocking code: the blocked screen replaces the page and the outcome is dropped. */
  | { type: "rejected"; code: DisplayErrorCode | null }
  /** Any successful fetch of the command's status: a poll, the refresh FAB or Retry. */
  | { type: "statusReceived"; status: TStatus }
  | { type: "windowElapsed" };

export const INITIAL_COMMAND_STATE = { kind: "idle" } as const;

export function commandReducer<TCommand, TStatus extends ReportedStatus>(
  state: CommandState<TCommand>,
  event: CommandEvent<TCommand, TStatus>,
  matchesCommand: MatchesCommand<TCommand, TStatus>,
): CommandState<TCommand> {
  switch (event.type) {
    case "started":
      if (state.kind === "sending" || state.kind === "confirming") return state;
      return {
        kind: "sending",
        command: event.command,
        baseline: Date.parse(event.lastUpdateTime),
      };
    case "accepted":
      return state.kind === "sending" ? { ...state, kind: "confirming" } : state;
    case "rejected":
      if (state.kind !== "sending") return state;
      return event.code === null
        ? { kind: "idle" }
        : { kind: "failed", command: state.command, code: event.code };
    case "statusReceived":
      return onStatus(state, event.status, matchesCommand);
    case "windowElapsed":
      return state.kind === "confirming" ? { kind: "unconfirmed", command: state.command } : state;
  }
}

function onStatus<TCommand, TStatus extends ReportedStatus>(
  state: CommandState<TCommand>,
  status: TStatus,
  matchesCommand: MatchesCommand<TCommand, TStatus>,
): CommandState<TCommand> {
  switch (state.kind) {
    case "idle":
    case "sending":
      return state;
    case "confirming":
      return isConfirmed(state, status, matchesCommand)
        ? { kind: "confirmed", command: state.command }
        : state;
    // Fresh data makes a resting phase's message obsolete.
    case "confirmed":
    case "unconfirmed":
    case "failed":
      return { kind: "idle" };
  }
}

/** The timestamp alone moves on any reported change, so the values must match the command too. */
function isConfirmed<TCommand, TStatus extends ReportedStatus>(
  inFlight: InFlight<TCommand>,
  status: TStatus,
  matchesCommand: MatchesCommand<TCommand, TStatus>,
): boolean {
  return matchesCommand(inFlight.command, status) && Date.parse(status.lastUpdateTime) > inFlight.baseline;
}

export function toCommandPhase<TCommand>(state: CommandState<TCommand>): CommandPhase<TCommand> {
  switch (state.kind) {
    case "idle":
      return state;
    case "sending":
    case "confirming":
      return { kind: state.kind, command: state.command };
    case "confirmed":
    case "unconfirmed":
    case "failed":
      return state;
  }
}
