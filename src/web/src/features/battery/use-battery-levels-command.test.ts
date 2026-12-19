import { matchesBatteryLevels } from "@/features/battery/use-battery-levels-command";
import { BATTERY_LEVELS } from "@/test/api-handlers";

describe("matchesBatteryLevels", () => {
  it.each([
    ["both levels match", 15, 80, true],
    ["only the charge limit matches", 20, 80, false],
    ["only the reserve level matches", 15, 90, false],
  ])("when %s", (_, reserveLevel, chargeLimit, expected) => {
    expect(matchesBatteryLevels({ reserveLevel, chargeLimit }, BATTERY_LEVELS)).toBe(expected);
  });
});
