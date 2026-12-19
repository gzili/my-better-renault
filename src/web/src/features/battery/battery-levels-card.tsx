import { useQuery } from "@tanstack/react-query";

import type { CommandControls } from "@/commands/use-command";
import { toStatusView } from "@/components/status-view";
import { BatteryLevelsCardView } from "@/features/battery/battery-levels-card-view";
import { batteryLevelsQueryOptions, type SetBatteryLevels } from "@/features/battery/queries";
import { useNow } from "@/lib/use-now";

/** Mount it only while the card is open: mounting fetches the levels, and unmounting drops unsaved edits. */
export function BatteryLevelsCard({ command }: { command: CommandControls<SetBatteryLevels> }) {
  const query = useQuery(batteryLevelsQueryOptions());
  const now = useNow();

  return (
    <BatteryLevelsCardView
      status={toStatusView(query)}
      phase={command.phase}
      now={now}
      onSave={command.send}
      onRetry={() => {
        void query.refetch();
      }}
    />
  );
}
