import { RefreshFab } from "@/app/refresh-fab";
import { PageColumn } from "@/components/page-column";
import { BatteryCard } from "@/features/battery/battery-card";
import { HvacControl } from "@/features/hvac/hvac-control";

/** Layout only. */
export function HomePage() {
  return (
    <PageColumn>
      <h1 className="text-2xl font-semibold">My Better Renault</h1>
      <BatteryCard />
      <HvacControl />
      <RefreshFab />
    </PageColumn>
  );
}
