import { Battery } from "lucide-react";
import { useId } from "react";

import type { components } from "@/api/schema";
import { RetryButton } from "@/components/action-button";
import { CheckFailedAlert } from "@/components/check-failed-alert";
import { StatusFooter } from "@/components/status-footer";
import type { StatusView } from "@/components/status-view";
import { Card, CardContent } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { formatPercent } from "@/lib/format-percent";

export type BatteryStatus = components["schemas"]["BatteryStatusResponse"];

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
            <Battery aria-hidden className="size-5" />
            Battery
          </h2>

          {/* Fixed height in every state (the action button's), so Retry appearing never shifts the card. */}
          <div className="flex min-h-11 items-center justify-between gap-4">
            {status.kind === "loading" ? (
              <div className="flex flex-col gap-1">
                <Skeleton className="h-9 w-20 motion-reduce:animate-none" />
                <Skeleton className="h-6 w-28 motion-reduce:animate-none" />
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
  const { batteryLevel, rangeKm } = status.status;
  return (
    <div className="flex flex-col gap-1">
      <p className={className}>{batteryLevel === null ? "—" : formatPercent(batteryLevel)}</p>
      {/* Floored: a range estimate should never promise a kilometre the car doesn't have. */}
      <p className="text-base">{rangeKm === null ? "—" : `${Math.floor(rangeKm)} km`}</p>
    </div>
  );
}
