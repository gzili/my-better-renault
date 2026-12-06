import { useQuery, type UseQueryResult } from "@tanstack/react-query";
import { useState } from "react";

import type { HvacAction } from "@/features/hvac/command-phase";
import { HvacControlView, type HvacStatus, type HvacStatusView } from "@/features/hvac/hvac-control-view";
import { hvacStatusQueryOptions } from "@/features/hvac/queries";
import { readSavedTemperature, saveTemperature } from "@/features/hvac/saved-temperature";
import { StartDrawer } from "@/features/hvac/start-drawer";
import { StopDrawer } from "@/features/hvac/stop-drawer";
import { useHvacCommand } from "@/features/hvac/use-hvac-command";
import { toDisplayErrorCode } from "@/lib/error-copy";
import { useNow } from "@/lib/use-now";

export function HvacControl() {
  const query = useQuery(hvacStatusQueryOptions());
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
        // M8 feeds the battery level; until then the low-battery warning stays hidden.
        batteryLevel={null}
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

// openapi-fetch types a success body as possibly undefined.
function toStatusView(query: UseQueryResult<HvacStatus | undefined>): HvacStatusView {
  // TanStack keeps the last data when a refetch fails, so data and error can coexist.
  const code = query.isError ? toDisplayErrorCode(query.error) : null;
  if (query.data !== undefined) {
    return {
      kind: "loaded",
      status: query.data,
      checkedAt: new Date(query.dataUpdatedAt),
      refreshError: code ?? undefined,
    };
  }
  // A blocking code renders as loading for the one render before the blocked screen replaces the page.
  if (code === null) return { kind: "loading" };
  return { kind: "error", code, retrying: query.isFetching };
}
