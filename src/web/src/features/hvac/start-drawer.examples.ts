import type { StartDrawerProps } from "@/features/hvac/start-drawer";

type Example = Pick<StartDrawerProps, "defaultTemperature" | "batteryLevel" | "socThreshold">;

/** Shared by the stories and the tests. */
export const startDrawerExamples = {
  default: { defaultTemperature: 21, batteryLevel: 80, socThreshold: 15 },
  atMinimum: { defaultTemperature: 18, batteryLevel: 80, socThreshold: 15 },
  atMaximum: { defaultTemperature: 25, batteryLevel: 80, socThreshold: 15 },
  lowBattery: { defaultTemperature: 21, batteryLevel: 12, socThreshold: 15 },
  /** Tests only: looks like lowBattery. */
  atThreshold: { defaultTemperature: 21, batteryLevel: 15, socThreshold: 15 },
  /** Tests only: looks like default. */
  batteryUnknown: { defaultTemperature: 21, batteryLevel: null, socThreshold: 15 },
} satisfies Record<string, Example>;
