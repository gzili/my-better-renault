import { RefreshFab } from "@/app/refresh-fab";
import { ActionRow } from "@/components/action-row";
import { PageColumn } from "@/components/page-column";
import { BatteryOverview } from "@/features/battery/battery-overview";
import { HvacButton } from "@/features/hvac/hvac-button";
import { HvacCard } from "@/features/hvac/hvac-card";
import { useHvacCommand } from "@/features/hvac/use-hvac-command";

/** Layout only; holds the HVAC command because the button and the card share it. */
export function HomePage() {
  const hvacCommand = useHvacCommand();

  return (
    <PageColumn>
      {/* The car's name heads the battery hero, so it sits closer than the column's gap. */}
      <div className="flex flex-col gap-1">
        <h1 className="text-xl font-semibold">Renault 5</h1>
        <BatteryOverview />
      </div>
      <ActionRow>
        <HvacButton command={hvacCommand} />
      </ActionRow>
      <HvacCard phase={hvacCommand.phase} />
      <RefreshFab />
    </PageColumn>
  );
}
