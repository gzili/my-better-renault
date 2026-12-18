import { useQuery } from "@tanstack/react-query";

import { toStatusView } from "@/components/status-view";
import { BatteryOverviewView } from "@/features/battery/battery-overview-view";
import { batteryStatusQueryOptions } from "@/features/battery/queries";
import { useNow } from "@/lib/use-now";

export function BatteryOverview() {
  const query = useQuery(batteryStatusQueryOptions());
  const now = useNow();

  return (
    <BatteryOverviewView
      status={toStatusView(query)}
      now={now}
      onRetry={() => {
        void query.refetch();
      }}
    />
  );
}
