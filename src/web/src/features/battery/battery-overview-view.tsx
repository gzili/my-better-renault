import { CircleCheck, CircleHelp, Clock, Plug, TriangleAlert, Zap } from "lucide-react";

import type { components } from "@/api/schema";
import { CheckFailedAlert } from "@/components/check-failed-alert";
import { RetryButton } from "@/components/retry-button";
import { StatusFooter } from "@/components/status-footer";
import type { StatusView } from "@/components/status-view";
import { Skeleton } from "@/components/ui/skeleton";
import { formatPercent } from "@/lib/format-percent";
import { formatTimeLeft } from "@/lib/format-time-left";
import { cn } from "@/lib/utils";

export type BatteryStatus = components["schemas"]["BatteryStatusResponse"];
type ChargeState = components["schemas"]["ChargeState"];

export interface BatteryOverviewViewProps {
  status: StatusView<BatteryStatus>;
  now: Date;
  onRetry: () => void;
}

export function BatteryOverviewView({ status, now, onRetry }: BatteryOverviewViewProps) {
  const loading = status.kind === "loading";

  return (
    <section aria-label="Battery" aria-busy={loading || undefined} className="flex flex-col">
      {/* No gap around the car: the image's own transparent margins space it. Not trimmed: the
          shadow would pull the car off-centre. */}
      <div className="flex flex-col gap-3">
        <div className="flex flex-col gap-1">
          {status.kind === "loading" ? (
            <>
              <Skeleton className="h-6 w-44" />
              <Skeleton className="h-5 w-36" />
            </>
          ) : status.kind === "error" ? (
            <>
              <p className="flex items-center gap-2 text-base font-medium">
                <BatteryMeter level={0} chargeState="unknown" />
                N/A
              </p>
              <div>
                <RetryButton retrying={status.retrying} onRetry={onRetry} />
              </div>
            </>
          ) : (
            <Values status={status.data} />
          )}
        </div>

        <CheckFailedAlert status={status} />
      </div>

      {/* Always rendered: it's not data, so the hero keeps its shape while loading or failed. A
          gitignored asset (Renault's image, public repo); if it's missing the box stays empty. */}
      <img
        src="/renault/car.webp"
        alt=""
        width={896}
        height={504}
        className="aspect-[896/504] w-full object-contain"
      />

      <StatusFooter status={status} now={now} layout="inline" />
    </section>
  );
}

function Values({ status }: { status: BatteryStatus }) {
  const { batteryLevel, rangeKm, chargeState, chargeTimeRemaining } = status;
  return (
    <>
      <p className="flex items-center gap-2 text-base font-medium">
        <BatteryMeter level={batteryLevel} chargeState={chargeState} />
        <span>
          {formatPercent(batteryLevel)} ({Math.floor(rangeKm)} km)
        </span>
        <ChargeIcon chargeState={chargeState} />
      </p>
      <p className="text-sm text-muted-foreground">{chargeLine(chargeState, chargeTimeRemaining)}</p>
    </>
  );
}

/**
 * Built from divs, not an icon: Lucide's batteries only come in fixed steps, and this one fills to
 * the level. Decorative; the percentage beside it says the same. It owns the charging motion, so the
 * charge icon stays still.
 */
function BatteryMeter({ level, chargeState }: { level: number; chargeState: ChargeState }) {
  const charging = chargeState === "charging";
  return (
    <span aria-hidden className="flex shrink-0 items-center">
      <span className="flex h-3.5 w-7 rounded-[3px] border border-muted-foreground p-px">
        <span
          className={cn(
            "rounded-[1.5px] bg-foreground",
            (charging || chargeState === "complete") && "bg-success",
            charging && "animate-pulse [animation-duration:3s]",
          )}
          style={{ width: `${Math.min(Math.max(level, 0), 100)}%` }}
        />
      </span>
      <span className="h-1.5 w-0.5 rounded-r-[1px] bg-muted-foreground" />
    </span>
  );
}

// Decorative: the charge line says the same in words. Colour only where it means something: success
// while charging or done, warning on a problem.
function ChargeIcon({ chargeState }: { chargeState: ChargeState }) {
  const className = "size-4 shrink-0";
  switch (chargeState) {
    case "unplugged":
      return null;
    case "charging":
      return <Zap aria-hidden className={cn(className, "fill-current text-success")} />;
    case "complete":
      return <CircleCheck aria-hidden className={cn(className, "text-success")} />;
    case "waitingForPower":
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

function chargeLine(chargeState: ChargeState, chargeTimeRemaining: BatteryStatus["chargeTimeRemaining"]) {
  switch (chargeState) {
    case "unplugged":
      return "Unplugged";
    case "charging": {
      // As reported, not counted down: like the official app, a refresh shows a newer estimate.
      const left = chargeTimeRemaining === null ? null : formatTimeLeft(chargeTimeRemaining.minutes);
      return left === null ? "Charging" : `Charging · ${left}`;
    }
    case "complete":
      return "Charge complete";
    case "waitingForPower":
      return "Plugged in, waiting for power";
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
