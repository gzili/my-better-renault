import { useState } from "react";

import { RefreshFab } from "@/app/refresh-fab";
import { isInFlight } from "@/commands/command-phase";
import { ActionRow } from "@/components/action-row";
import { PageColumn } from "@/components/page-column";
import { Collapsible, CollapsibleContent } from "@/components/ui/collapsible";
import { BatteryLevelsButton } from "@/features/battery/battery-levels-button";
import { BatteryLevelsCard } from "@/features/battery/battery-levels-card";
import { BatteryOverview } from "@/features/battery/battery-overview";
import { useBatteryLevelsCommand } from "@/features/battery/use-battery-levels-command";
import { HvacButton } from "@/features/hvac/hvac-button";
import { HvacCard } from "@/features/hvac/hvac-card";
import { useHvacCommand } from "@/features/hvac/use-hvac-command";

/** Layout only; holds what a button and its card share: each command, and whether the levels card is open. */
export function HomePage() {
  const hvacCommand = useHvacCommand();
  const batteryLevelsCommand = useBatteryLevelsCommand();
  const [levelsOpen, setLevelsOpen] = useState(false);

  return (
    <PageColumn>
      {/* The car's name heads the battery hero, so it sits closer than the column's gap. */}
      <div className="flex flex-col gap-1">
        <h1 className="text-xl font-semibold">Renault 5</h1>
        <BatteryOverview />
      </div>
      {/* One item in the column: the gap above the card sits inside the collapsible content, so that it grows
          with the card and takes no space while closed. */}
      <div>
        <ActionRow>
          <HvacButton command={hvacCommand} />
          <BatteryLevelsButton
            open={levelsOpen}
            onOpenChange={setLevelsOpen}
            saving={isInFlight(batteryLevelsCommand.phase)}
          />
        </ActionRow>
        <Collapsible open={levelsOpen}>
          <CollapsibleContent>
            {/* pb-px: room for the card's ring, which the clipping would cut off. */}
            <div className="pt-4 pb-px">
              <BatteryLevelsCard command={batteryLevelsCommand} />
            </div>
          </CollapsibleContent>
        </Collapsible>
      </div>
      <HvacCard phase={hvacCommand.phase} />
      <RefreshFab />
    </PageColumn>
  );
}
