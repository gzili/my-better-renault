import type { components } from "@/api/schema";
import type { SetBatteryLevels } from "@/features/battery/queries";

export type BatteryLevels = components["schemas"]["BatteryLevelsResponse"];

/** What the car accepts (docs/renault-contract.md#battery-levels); the backend rejects anything else. */
export const RESERVE_LEVEL_RANGE = { min: 15, max: 45 };
export const CHARGE_LIMIT_RANGE = { min: 55, max: 100 };
export const LEVEL_STEP = 5;

/** The levels changed but not saved. A level equal to the reported one is not an edit. */
export type LevelEdits = Partial<SetBatteryLevels>;

/** Drops the edits that ask for what the car already reports. */
export function withoutUnchanged(edits: LevelEdits, reported: BatteryLevels): LevelEdits {
  const { reserveLevel, chargeLimit } = edits;
  return {
    ...(reserveLevel !== undefined && reserveLevel !== reported.reserveLevel ? { reserveLevel } : {}),
    ...(chargeLimit !== undefined && chargeLimit !== reported.chargeLimit ? { chargeLimit } : {}),
  };
}
