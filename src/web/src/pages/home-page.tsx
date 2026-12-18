import { RefreshFab } from "@/app/refresh-fab";
import { PageColumn } from "@/components/page-column";
import { BatteryOverview } from "@/features/battery/battery-overview";
import { HvacControl } from "@/features/hvac/hvac-control";

/** Layout only. */
export function HomePage() {
  return (
    <PageColumn>
      {/* The car's name heads the battery hero, so it sits closer than the column's gap. */}
      <div className="flex flex-col gap-1">
        <h1 className="text-xl font-semibold">Renault 5</h1>
        <BatteryOverview />
      </div>
      <HvacControl />
      <RefreshFab />
    </PageColumn>
  );
}
