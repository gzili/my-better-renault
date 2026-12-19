import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect } from "react";

import type { CommandPhase } from "@/commands/command-phase";
import { useCommand, type CommandDefinition } from "@/commands/use-command";
import { batteryStatusQueryOptions } from "@/features/battery/queries";
import type { HvacStatus } from "@/features/hvac/hvac-status";
import {
  hvacCommandMutationOptions,
  hvacStatusQueryOptions,
  type HvacCommand,
} from "@/features/hvac/queries";

export interface HvacCommandControls {
  phase: CommandPhase<HvacCommand>;
  start: (temperature: number) => void;
  stop: () => void;
}

export function matchesHvacCommand(command: HvacCommand, status: HvacStatus): boolean {
  return status.state === (command.action === "start" ? "on" : "off");
}

const HVAC_COMMAND: CommandDefinition<HvacCommand, HvacStatus> = {
  mutationOptions: hvacCommandMutationOptions(),
  statusQueryKey: hvacStatusQueryOptions().queryKey,
  matchesCommand: matchesHvacCommand,
};

/** Starts and stops climate. Call it once per page, like `useCommand`. */
export function useHvacCommand(): HvacCommandControls {
  const queryClient = useQueryClient();
  const { phase, send } = useCommand(HVAC_COMMAND);

  // Once per command: both end states are terminal (docs/architecture.md#frontend-data-fetching).
  // cancelRefetch: false joins a battery fetch already in flight instead of aborting it, which would waste its Renault request.
  const ended = phase.kind === "confirmed" || phase.kind === "unconfirmed";
  useEffect(() => {
    if (!ended) return;
    void queryClient.invalidateQueries(
      { queryKey: batteryStatusQueryOptions().queryKey, exact: true },
      { cancelRefetch: false },
    );
  }, [ended, queryClient]);

  const start = useCallback(
    (temperature: number) => {
      send({ action: "start", temperature });
    },
    [send],
  );
  const stop = useCallback(() => {
    send({ action: "stop" });
  }, [send]);

  return { phase, start, stop };
}
