import type { CommandPhase } from "@/commands/command-phase";

/** Progress copy while a command is in flight, otherwise `null`. */
export function commandProgress(phase: CommandPhase<unknown>): string | null {
  switch (phase.kind) {
    case "sending":
      return "Sending command…";
    case "confirming":
      return "Waiting for the car…";
    case "idle":
    case "confirmed":
    case "unconfirmed":
    case "failed":
      return null;
  }
}
