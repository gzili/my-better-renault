import { useId } from "react";

import { CommandAlert } from "@/commands/command-alert";
import type { CommandPhase } from "@/commands/command-phase";
import { commandProgress } from "@/commands/command-progress";
import { CheckFailedAlert } from "@/components/check-failed-alert";
import { ModeFan2 } from "@/components/icons/mode-fan-2";
import { RetryButton } from "@/components/retry-button";
import { StatusFooter } from "@/components/status-footer";
import { Card, CardContent } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import type { HvacStatus, HvacStatusView } from "@/features/hvac/hvac-status";
import type { HvacCommand } from "@/features/hvac/queries";
import { formatPercent } from "@/lib/format-percent";
import { formatTemperature } from "@/lib/format-temperature";

export interface HvacCardViewProps {
  status: HvacStatusView;
  phase: CommandPhase<HvacCommand>;
  now: Date;
  onRetry: () => void;
}

export function HvacCardView({ status, phase, now, onRetry }: HvacCardViewProps) {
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
                  {status.kind === "error" ? "N/A" : <StatusLine status={status.status} phase={phase} />}
                </p>
              )}
            </div>
            {status.kind === "error" ? <RetryButton retrying={status.retrying} onRetry={onRetry} /> : null}
          </div>

          <CommandAlert phase={phase} failedTitle={failedTitle} unconfirmedHint={refusalHint(status)} />
          <CheckFailedAlert status={status} />
          <StatusFooter status={status} now={now} />
        </CardContent>
      </Card>
    </section>
  );
}

/** The last reported state, also while a command is in flight: only the detail after it gives way to progress. */
function StatusLine({ status, phase }: { status: HvacStatus; phase: CommandPhase<HvacCommand> }) {
  return (
    <>
      {status.state === "on" ? (
        <span className="font-medium text-foreground">Active</span>
      ) : (
        <span>Inactive</span>
      )}
      {" · "}
      <span>{commandProgress(phase) ?? `Internal ${formatTemperature(status.internalTemperature)}`}</span>
    </>
  );
}

function failedTitle(command: HvacCommand): string {
  return command.action === "start" ? "Start failed" : "Stop failed";
}

function refusalHint(status: HvacStatusView): string | undefined {
  // A command needs a loaded status, so an unconfirmed one always has it.
  if (status.kind !== "loaded") return undefined;
  return `If the battery is at or below ${formatPercent(status.status.socThreshold)}, the car may refuse climate control.`;
}
