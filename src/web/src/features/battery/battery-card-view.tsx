import { BatteryMedium, CircleCheck, CircleHelp, Clock, Plug, TriangleAlert, Zap } from "lucide-react";
import { useId } from "react";

import type { components } from "@/api/schema";
import { RetryButton } from "@/components/action-button";
import { CheckFailedAlert } from "@/components/check-failed-alert";
import { StatusFooter } from "@/components/status-footer";
import type { StatusView } from "@/components/status-view";
import { Card, CardContent } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { formatPercent } from "@/lib/format-percent";
import { formatTimeLeft } from "@/lib/format-time-left";
import { cn } from "@/lib/utils";

export type BatteryStatus = components["schemas"]["BatteryStatusResponse"];
type ChargeState = components["schemas"]["ChargeState"];

export interface BatteryCardViewProps {
  status: StatusView<BatteryStatus>;
  now: Date;
  onRetry: () => void;
}

export function BatteryCardView({ status, now, onRetry }: BatteryCardViewProps) {
  const headingId = useId();
  const loading = status.kind === "loading";

  return (
    <section aria-labelledby={headingId} aria-busy={loading || undefined}>
      <Card>
        <CardContent className="flex flex-col gap-3">
          <h2 id={headingId} className="flex items-center gap-2 text-base font-medium">
            <BatteryMedium aria-hidden className="size-5" />
            Battery
          </h2>

          {/* Fixed height in every state (the action button's), so Retry appearing never shifts the card. */}
          <div className="flex min-h-11 items-center justify-between gap-4">
            {status.kind === "loading" ? (
              <div className="flex flex-col gap-1">
                <Skeleton className="h-9 w-20" />
                <Skeleton className="h-6 w-28" />
              </div>
            ) : (
              <>
                <Values status={status} />
                {/* The right side is the card's action slot; only Retry uses it so far. */}
                {status.kind === "error" ? (
                  <RetryButton retrying={status.retrying} onRetry={onRetry} />
                ) : null}
              </>
            )}
          </div>

          <CheckFailedAlert status={status} />
          <StatusFooter status={status} now={now} />
        </CardContent>
      </Card>
    </section>
  );
}

function Values({ status }: { status: Exclude<StatusView<BatteryStatus>, { kind: "loading" }> }) {
  const className = "text-3xl leading-9 font-semibold";
  if (status.kind === "error") return <p className={className}>N/A</p>;
  const { batteryLevel, rangeKm, chargeState, chargeTimeRemaining } = status.status;
  return (
    <div className="flex flex-col gap-1">
      <p className={className}>{formatPercent(batteryLevel)}</p>
      {/* Floored: a range estimate should never promise a kilometre the car doesn't have. */}
      <p className="text-base">{`${Math.floor(rangeKm)} km`}</p>
      {chargeState === "unplugged" ? null : (
        <p className="flex items-center gap-1.5 text-sm">
          <ChargeIcon chargeState={chargeState} />
          <span>{chargeLine(chargeState, chargeTimeRemaining)}</span>
        </p>
      )}
    </div>
  );
}

// Decorative: the text says the same in words. Colour is on the icon only, never the text, and only
// where it means something: success while charging or done, warning on a problem.
function ChargeIcon({ chargeState }: { chargeState: Exclude<ChargeState, "unplugged"> }) {
  const className = "size-4 shrink-0";
  switch (chargeState) {
    case "charging":
      return (
        <Zap
          aria-hidden
          className={cn(className, "animate-pulse fill-current text-success [animation-duration:3s]")}
        />
      );
    case "complete":
      return <CircleCheck aria-hidden className={cn(className, "text-success")} />;
    case "notCharging":
      return <Plug aria-hidden className={cn(className, "text-muted-foreground")} />;
    case "scheduled":
      return <Clock aria-hidden className={cn(className, "text-muted-foreground")} />;
    case "problem":
      return <TriangleAlert aria-hidden className={cn(className, "text-warning")} />;
    case "unknown":
      return <CircleHelp aria-hidden className={cn(className, "text-muted-foreground")} />;
  }
}

function chargeLine(
  chargeState: Exclude<ChargeState, "unplugged">,
  chargeTimeRemaining: BatteryStatus["chargeTimeRemaining"],
) {
  switch (chargeState) {
    case "charging": {
      // As reported, not counted down: like the official app, a refresh shows a newer estimate.
      const left = chargeTimeRemaining === null ? null : formatTimeLeft(chargeTimeRemaining.minutes);
      return left === null ? "Charging" : `Charging · ${left}`;
    }
    case "complete":
      return "Charge complete";
    case "notCharging":
      return "Plugged in, not charging";
    case "scheduled":
      return "Waiting for scheduled charge";
    case "problem":
      return "Charging problem";
    case "unknown":
      return "Charging state unknown";
  }
}
