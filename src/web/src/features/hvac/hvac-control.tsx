import { useQuery } from "@tanstack/react-query";
import { useState } from "react";

import { toStatusView } from "@/components/status-view";
import { batteryStatusQueryOptions } from "@/features/battery/queries";
import type { HvacAction } from "@/features/hvac/command-phase";
import { HvacControlView } from "@/features/hvac/hvac-control-view";
import { hvacStatusQueryOptions } from "@/features/hvac/queries";
import { readSavedTemperature, saveTemperature } from "@/features/hvac/saved-temperature";
import { StartDrawer } from "@/features/hvac/start-drawer";
import { StopDrawer } from "@/features/hvac/stop-drawer";
import { useHvacCommand } from "@/features/hvac/use-hvac-command";
import { useNow } from "@/lib/use-now";

export function HvacControl() {
  const query = useQuery(hvacStatusQueryOptions());
  // Same key as the battery card, so this joins its fetch rather than adding one.
  const batteryLevel = useQuery(batteryStatusQueryOptions()).data?.batteryLevel ?? null;
  const now = useNow();
  const command = useHvacCommand();
  const [openDrawer, setOpenDrawer] = useState<HvacAction | null>(null);
  const [savedTemperature, setSavedTemperature] = useState(readSavedTemperature);
  const status = query.data;

  const onOpenChange = (open: boolean) => {
    if (!open) setOpenDrawer(null);
  };

  return (
    <>
      <HvacControlView
        status={toStatusView(query)}
        command={command.phase}
        now={now}
        onOpen={() => {
          // The view offers no button for an unknown state.
          if (status?.state === "off") setOpenDrawer("start");
          if (status?.state === "on") setOpenDrawer("stop");
        }}
        onRetry={() => {
          void query.refetch();
        }}
      />
      <StartDrawer
        open={openDrawer === "start"}
        onOpenChange={onOpenChange}
        defaultTemperature={savedTemperature}
        batteryLevel={batteryLevel}
        socThreshold={status?.socThreshold ?? null}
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
