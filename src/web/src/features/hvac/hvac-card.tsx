import { useQuery } from "@tanstack/react-query";

import type { CommandPhase } from "@/commands/command-phase";
import { toStatusView } from "@/components/status-view";
import { HvacCardView } from "@/features/hvac/hvac-card-view";
import { hvacStatusQueryOptions, type HvacCommand } from "@/features/hvac/queries";
import { useNow } from "@/lib/use-now";

export function HvacCard({ phase }: { phase: CommandPhase<HvacCommand> }) {
  const query = useQuery(hvacStatusQueryOptions());
  const now = useNow();

  return (
    <HvacCardView
      status={toStatusView(query)}
      phase={phase}
      now={now}
      onRetry={() => {
        void query.refetch();
      }}
    />
  );
}
