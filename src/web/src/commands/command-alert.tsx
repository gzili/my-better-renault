import { CircleAlert, TriangleAlert } from "lucide-react";

import { CONFIRMATION_WINDOW_MS } from "@/commands/command-constants";
import type { CommandPhase } from "@/commands/command-phase";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { errorCopy } from "@/lib/error-copy";

export interface CommandAlertProps<TCommand> {
  phase: CommandPhase<TCommand>;
  failedTitle: (command: TCommand) => string;
  /** A likely reason for the car's silence, added to the unconfirmed copy. */
  unconfirmedHint?: string;
}

/** The last command's outcome when it needs attention: failed, or not confirmed by the car. */
export function CommandAlert<TCommand>({ phase, failedTitle, unconfirmedHint }: CommandAlertProps<TCommand>) {
  switch (phase.kind) {
    case "idle":
    case "sending":
    case "confirming":
    case "confirmed":
      return null;
    case "unconfirmed":
      return (
        <Alert variant="warning">
          <TriangleAlert aria-hidden />
          <AlertTitle>Not confirmed by the car</AlertTitle>
          <AlertDescription>
            {`Renault accepted the command, but the car hasn't reported back within ${CONFIRMATION_WINDOW_MS / 1000} s. The status shown may be out of date — refresh to check.`}
            {unconfirmedHint === undefined ? null : ` ${unconfirmedHint}`}
          </AlertDescription>
        </Alert>
      );
    case "failed":
      return (
        <Alert variant="destructive">
          <CircleAlert aria-hidden />
          <AlertTitle>{failedTitle(phase.command)}</AlertTitle>
          <AlertDescription>{errorCopy(phase.code)}</AlertDescription>
        </Alert>
      );
  }
}
