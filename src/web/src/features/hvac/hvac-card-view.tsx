import { CircleAlert, TriangleAlert } from "lucide-react";
import { useId } from "react";

import { CheckFailedAlert } from "@/components/check-failed-alert";
import { ModeFan2 } from "@/components/icons/mode-fan-2";
import { RetryButton } from "@/components/retry-button";
import { StatusFooter } from "@/components/status-footer";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Card, CardContent } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import type { CommandPhase } from "@/features/hvac/command-phase";
import { CONFIRMATION_WINDOW_MS } from "@/features/hvac/hvac-constants";
import type { HvacStatus, HvacStatusView } from "@/features/hvac/hvac-status";
import { errorCopy } from "@/lib/error-copy";
import { formatPercent } from "@/lib/format-percent";
import { formatTemperature } from "@/lib/format-temperature";

export interface HvacCardViewProps {
  status: HvacStatusView;
  command: CommandPhase;
  now: Date;
  onRetry: () => void;
}

export function HvacCardView({ status, command, now, onRetry }: HvacCardViewProps) {
  const headingId = useId();
  const loading = status.kind === "loading";

  return (
    <section aria-labelledby={headingId} aria-busy={loading || undefined}>
      <Card>
        <CardContent className="flex flex-col gap-4">
          <div className="flex items-center gap-4">
            {/* A label, not a state: the action button carries the state's colour and motion. */}
            <ModeFan2 aria-hidden className="size-6 shrink-0 text-muted-foreground" />
            <div className="flex min-w-0 flex-1 flex-col gap-0.5">
              <h2 id={headingId} className="text-lg leading-6 font-semibold">
                Climate
              </h2>
              {status.kind === "loading" ? (
                <Skeleton className="h-5 w-40" />
              ) : (
                <p className="text-sm text-muted-foreground">
                  {status.kind === "error" ? "N/A" : <StatusLine status={status.status} command={command} />}
                </p>
              )}
            </div>
            {status.kind === "error" ? <RetryButton retrying={status.retrying} onRetry={onRetry} /> : null}
          </div>

          <CommandAlert command={command} status={status} />
          <CheckFailedAlert status={status} />
          <StatusFooter status={status} now={now} />
        </CardContent>
      </Card>
    </section>
  );
}

/** The last reported state, also while a command is in flight: only the detail after it gives way to progress. */
function StatusLine({ status, command }: { status: HvacStatus; command: CommandPhase }) {
  return (
    <>
      {status.state === "on" ? (
        <span className="font-medium text-foreground">Active</span>
      ) : (
        <span>Inactive</span>
      )}
      {" · "}
      <span>{commandProgress(command) ?? `Internal ${formatTemperature(status.internalTemperature)}`}</span>
    </>
  );
}

function commandProgress(command: CommandPhase): string | null {
  switch (command.phase) {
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

function CommandAlert({ command, status }: { command: CommandPhase; status: HvacStatusView }) {
  switch (command.phase) {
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
          <AlertDescription>{unconfirmedCopy(status)}</AlertDescription>
        </Alert>
      );
    case "failed":
      return (
        <Alert variant="destructive">
          <CircleAlert aria-hidden />
          <AlertTitle>{command.action === "start" ? "Start failed" : "Stop failed"}</AlertTitle>
          <AlertDescription>{errorCopy(command.code)}</AlertDescription>
        </Alert>
      );
  }
}

function unconfirmedCopy(status: HvacStatusView): string {
  const base = `Renault accepted the command, but the car hasn't reported back within ${CONFIRMATION_WINDOW_MS / 1000} s. The status shown may be out of date — refresh to check.`;
  // A command needs a loaded status, so an unconfirmed one always has it.
  if (status.kind !== "loaded") return base;
  return `${base} If the battery is at or below ${formatPercent(status.status.socThreshold)}, the car may refuse climate control.`;
}
