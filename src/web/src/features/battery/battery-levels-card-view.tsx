import { useState } from "react";

import { CommandAlert } from "@/commands/command-alert";
import { isInFlight, type CommandPhase } from "@/commands/command-phase";
import { commandProgress } from "@/commands/command-progress";
import { CheckFailedAlert } from "@/components/check-failed-alert";
import { RetryButton } from "@/components/retry-button";
import { StatusFooter } from "@/components/status-footer";
import type { StatusView } from "@/components/status-view";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { Slider } from "@/components/ui/slider";
import {
  CHARGE_LIMIT_RANGE,
  LEVEL_STEP,
  RESERVE_LEVEL_RANGE,
  withoutUnchanged,
  type BatteryLevels,
  type LevelEdits,
} from "@/features/battery/battery-levels";
import type { SetBatteryLevels } from "@/features/battery/queries";
import { formatPercent } from "@/lib/format-percent";
import { cn } from "@/lib/utils";

export interface BatteryLevelsCardViewProps {
  status: StatusView<BatteryLevels>;
  phase: CommandPhase<SetBatteryLevels>;
  now: Date;
  defaultEdits?: LevelEdits;
  onSave: (levels: SetBatteryLevels) => void;
  onRetry: () => void;
}

export function BatteryLevelsCardView({ status, now, onRetry, ...form }: BatteryLevelsCardViewProps) {
  return (
    <section aria-label="Battery levels" aria-busy={status.kind === "loading" || undefined}>
      <Card>
        <CardContent className="flex flex-col gap-4">
          {status.kind === "loading" ? (
            <LoadingForm />
          ) : status.kind === "error" ? (
            <>
              <CheckFailedAlert status={status} />
              <RetryButton retrying={status.retrying} onRetry={onRetry} />
            </>
          ) : (
            <LevelsForm status={status} {...form} />
          )}
          {/* No report time: it is when the levels last changed, so it would read as stale data. */}
          <StatusFooter status={status} now={now} layout="checkedOnly" />
        </CardContent>
      </Card>
    </section>
  );
}

function LevelsForm({
  status,
  phase,
  defaultEdits = {},
  onSave,
}: Omit<BatteryLevelsCardViewProps, "status" | "now" | "onRetry"> & {
  status: Extract<StatusView<BatteryLevels>, { kind: "loaded" }>;
}) {
  const reported = status.status;
  const [edits, setEdits] = useState(defaultEdits);
  // Newly reported levels settle the edits they match, so a confirmed save leaves none behind.
  const [lastReported, setLastReported] = useState(reported);
  if (reported !== lastReported) {
    setLastReported(reported);
    setEdits(withoutUnchanged(edits, reported));
  }

  const saving = isInFlight(phase);
  // In flight, the sliders belong to the command, whatever a poll reports.
  const shown = saving
    ? phase.command
    : {
        reserveLevel: edits.reserveLevel ?? reported.reserveLevel,
        chargeLimit: edits.chargeLimit ?? reported.chargeLimit,
      };
  const edited = Object.keys(edits).length > 0;
  const edit = (change: LevelEdits) => {
    setEdits(withoutUnchanged({ ...edits, ...change }, reported));
  };

  return (
    <>
      <div className="flex flex-col gap-2">
        <LevelSlider
          label="Reserve level"
          value={shown.reserveLevel}
          range={RESERVE_LEVEL_RANGE}
          disabled={saving}
          onChange={(reserveLevel) => {
            edit({ reserveLevel });
          }}
        />
        <LevelSlider
          label="Charge limit"
          // Green means charging, as in the hero; the reserve has nothing to do with it.
          className="**:data-[slot=slider-range]:bg-success"
          value={shown.chargeLimit}
          range={CHARGE_LIMIT_RANGE}
          disabled={saving}
          onChange={(chargeLimit) => {
            edit({ chargeLimit });
          }}
        />
      </div>
      <CommandAlert phase={phase} failedTitle={() => "Save failed"} />
      <CheckFailedAlert status={status} />
      <Button
        // Full opacity while busy: dimming means there is nothing to save.
        className={cn("h-11 text-base", saving && "disabled:opacity-100")}
        disabled={saving || !edited}
        onClick={() => {
          onSave(shown);
        }}
      >
        {commandProgress(phase) ?? "Save"}
      </Button>
    </>
  );
}

function LevelSlider({
  label,
  value,
  range,
  disabled,
  className,
  onChange,
}: {
  label: string;
  value: number;
  range: { min: number; max: number };
  disabled: boolean;
  className?: string;
  onChange: (value: number) => void;
}) {
  return (
    <div>
      <p className="text-sm">{`${label}: ${formatPercent(value)}`}</p>
      <Slider
        aria-label={label}
        className={cn("h-11", className)}
        min={range.min}
        max={range.max}
        step={LEVEL_STEP}
        value={[value]}
        disabled={disabled}
        onValueChange={([next]) => {
          if (next !== undefined) onChange(next);
        }}
      />
    </div>
  );
}

/** As tall as the loaded form: the card grows open once and must not jump when the levels arrive. */
function LoadingForm() {
  return (
    <>
      <div className="flex flex-col gap-2">
        <LoadingSlider />
        <LoadingSlider />
      </div>
      <Skeleton className="h-11 rounded-lg" />
    </>
  );
}

function LoadingSlider() {
  return (
    <div>
      <Skeleton className="h-5 w-36" />
      <div className="flex h-11 items-center">
        <Skeleton className="h-1.5 w-full" />
      </div>
    </div>
  );
}
