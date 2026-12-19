import { useQuery } from "@tanstack/react-query";

import { toStatusView } from "@/components/status-view";
import type { CommandPhase } from "@/features/hvac/command-phase";
import { HvacCardView } from "@/features/hvac/hvac-card-view";
import { hvacStatusQueryOptions } from "@/features/hvac/queries";
import { useNow } from "@/lib/use-now";

export function HvacCard({ phase }: { phase: CommandPhase }) {
  const query = useQuery(hvacStatusQueryOptions());
  const now = useNow();

  return (
    <HvacCardView
      status={toStatusView(query)}
      command={phase}
      now={now}
      onRetry={() => {
        void query.refetch();
      }}
    />
  );
}
