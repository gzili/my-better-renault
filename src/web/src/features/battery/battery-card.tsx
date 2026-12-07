import { useQuery } from "@tanstack/react-query";

import { toStatusView } from "@/components/status-view";
import { BatteryCardView } from "@/features/battery/battery-card-view";
import { batteryStatusQueryOptions } from "@/features/battery/queries";
import { useNow } from "@/lib/use-now";

export function BatteryCard() {
  const query = useQuery(batteryStatusQueryOptions());
  const now = useNow();

  return (
    <BatteryCardView
      status={toStatusView(query)}
      now={now}
      onRetry={() => {
        void query.refetch();
      }}
    />
  );
}
