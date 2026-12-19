import { useQuery } from "@tanstack/react-query";
import { useState } from "react";

import { toStatusView } from "@/components/status-view";
import { batteryStatusQueryOptions } from "@/features/battery/queries";
import type { HvacAction } from "@/features/hvac/command-phase";
import { HvacButtonView } from "@/features/hvac/hvac-button-view";
import { hvacStatusQueryOptions } from "@/features/hvac/queries";
import { readSavedTemperature, saveTemperature } from "@/features/hvac/saved-temperature";
import { StartDrawer } from "@/features/hvac/start-drawer";
import { StopDrawer } from "@/features/hvac/stop-drawer";
import type { HvacCommandControls } from "@/features/hvac/use-hvac-command";

export function HvacButton({ command }: { command: HvacCommandControls }) {
  const query = useQuery(hvacStatusQueryOptions());
  // Same key as the battery overview, so this joins its fetch rather than adding one.
  const batteryLevel = useQuery(batteryStatusQueryOptions()).data?.batteryLevel ?? null;
  const [openDrawer, setOpenDrawer] = useState<HvacAction | null>(null);
  const [savedTemperature, setSavedTemperature] = useState(readSavedTemperature);

  const onOpenChange = (open: boolean) => {
    if (!open) setOpenDrawer(null);
  };

  return (
    <>
      <HvacButtonView status={toStatusView(query)} command={command.phase} onOpen={setOpenDrawer} />
      <StartDrawer
        open={openDrawer === "start"}
        onOpenChange={onOpenChange}
        defaultTemperature={savedTemperature}
        batteryLevel={batteryLevel}
        socThreshold={query.data?.socThreshold ?? null}
        onStart={(temperature) => {
          saveTemperature(temperature);
          setSavedTemperature(temperature);
          command.start(temperature);
        }}
      />
      <StopDrawer open={openDrawer === "stop"} onOpenChange={onOpenChange} onStop={command.stop} />
    </>
  );
}
