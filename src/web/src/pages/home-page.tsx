import { RefreshFab } from "@/app/refresh-fab";
import { PageColumn } from "@/components/page-column";
import { HvacControl } from "@/features/hvac/hvac-control";

/** Layout only. The battery card (M8) goes above the HVAC control. */
export function HomePage() {
  return (
    <PageColumn>
      <h1 className="text-2xl font-semibold">My Better Renault</h1>
      <HvacControl />
      <RefreshFab />
    </PageColumn>
  );
}
