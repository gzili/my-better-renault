import { Minus, Play, Plus, TriangleAlert } from "lucide-react";
import { useId, useState } from "react";

import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import {
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerDescription,
  DrawerFooter,
  DrawerHeader,
  DrawerTitle,
} from "@/components/ui/drawer";
import { MAX_TEMPERATURE, MIN_TEMPERATURE } from "@/features/hvac/hvac-constants";
import { formatPercent } from "@/lib/format-percent";
import { formatTemperature } from "@/lib/format-temperature";

export interface StartDrawerProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** The last temperature sent from this device, already within range. */
  defaultTemperature: number;
  /** `null` while the battery is loading or failed: no warning is shown. */
  batteryLevel: number | null;
  socThreshold: number | null;
  onStart: (temperature: number) => void;
}

export function StartDrawer({ open, onOpenChange, ...body }: StartDrawerProps) {
  return (
    <Drawer open={open} onOpenChange={onOpenChange}>
      <DrawerContent className="mx-auto max-w-[480px]">
        {/* Inside the content, which unmounts on close: reopening starts from defaultTemperature again. */}
        <StartDrawerBody {...body} />
      </DrawerContent>
    </Drawer>
  );
}

function StartDrawerBody({
  defaultTemperature,
  batteryLevel,
  socThreshold,
  onStart,
}: Omit<StartDrawerProps, "open" | "onOpenChange">) {
  const [temperature, setTemperature] = useState(defaultTemperature);
  const labelId = useId();
  const lowBattery = batteryLevel !== null && socThreshold !== null && batteryLevel <= socThreshold;

  return (
    <>
      <DrawerHeader>
        <DrawerTitle className="text-lg">Start climate control</DrawerTitle>
        <DrawerDescription>The car heats or cools the cabin to this temperature.</DrawerDescription>
      </DrawerHeader>

      <div className="flex flex-col gap-4 px-4">
        <div role="group" aria-labelledby={labelId} className="flex flex-col items-center gap-2">
          <span id={labelId} className="text-sm">
            Temperature
          </span>
          <div className="flex items-center gap-6">
            <Button
              variant="outline"
              className="size-11"
              aria-label="Decrease temperature"
              disabled={temperature <= MIN_TEMPERATURE}
              onClick={() => {
                setTemperature((t) => t - 1);
              }}
            >
              <Minus aria-hidden className="size-5" />
            </Button>
            {/* <output> is a polite live region: each step is announced. */}
            <output className="min-w-28 text-center text-4xl font-semibold tabular-nums">
              {formatTemperature(temperature)}
            </output>
            <Button
              variant="outline"
              className="size-11"
              aria-label="Increase temperature"
              disabled={temperature >= MAX_TEMPERATURE}
              onClick={() => {
                setTemperature((t) => t + 1);
              }}
            >
              <Plus aria-hidden className="size-5" />
            </Button>
          </div>
        </div>

        {lowBattery ? (
          <Alert variant="warning">
            <TriangleAlert aria-hidden />
            <AlertTitle>Low battery</AlertTitle>
            <AlertDescription>
              {`Battery ${formatPercent(batteryLevel)} is at or below the car's ${formatPercent(socThreshold)} limit for climate control. The car will likely refuse.`}
            </AlertDescription>
          </Alert>
        ) : null}
      </div>

      {/* Start above Cancel: the thumb rests on the bottom button, so a stray tap there does nothing. */}
      <DrawerFooter>
        <DrawerClose asChild>
          <Button
            className="h-11 text-base"
            onClick={() => {
              onStart(temperature);
            }}
          >
            <Play aria-hidden className="size-5" />
            Start
          </Button>
        </DrawerClose>
        <DrawerClose asChild>
          <Button variant="outline" className="h-11 text-base">
            Cancel
          </Button>
        </DrawerClose>
      </DrawerFooter>
    </>
  );
}
