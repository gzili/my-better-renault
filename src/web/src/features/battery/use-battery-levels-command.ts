import { useCommand, type CommandControls, type CommandDefinition } from "@/commands/use-command";
import type { BatteryLevels } from "@/features/battery/battery-levels";
import {
  batteryLevelsQueryOptions,
  setBatteryLevelsMutationOptions,
  type SetBatteryLevels,
} from "@/features/battery/queries";

export function matchesBatteryLevels(command: SetBatteryLevels, reported: BatteryLevels): boolean {
  return command.reserveLevel === reported.reserveLevel && command.chargeLimit === reported.chargeLimit;
}

const BATTERY_LEVELS_COMMAND: CommandDefinition<SetBatteryLevels, BatteryLevels> = {
  mutationOptions: setBatteryLevelsMutationOptions(),
  statusQueryKey: batteryLevelsQueryOptions().queryKey,
  matchesCommand: matchesBatteryLevels,
};

/** Saves the battery levels. Call it once per page, like `useCommand`. */
export function useBatteryLevelsCommand(): CommandControls<SetBatteryLevels> {
  return useCommand(BATTERY_LEVELS_COMMAND);
}
