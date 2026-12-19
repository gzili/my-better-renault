import { withoutUnchanged } from "@/features/battery/battery-levels";
import { BATTERY_LEVELS } from "@/test/api-handlers";

describe("withoutUnchanged", () => {
  it("keeps the levels that differ from the reported ones", () => {
    const edits = { reserveLevel: 20, chargeLimit: 90 };

    expect(withoutUnchanged(edits, BATTERY_LEVELS)).toEqual(edits);
  });

  it("drops each level that equals the reported one", () => {
    expect(withoutUnchanged({ reserveLevel: 15, chargeLimit: 90 }, BATTERY_LEVELS)).toEqual({
      chargeLimit: 90,
    });
    expect(withoutUnchanged({ reserveLevel: 20, chargeLimit: 80 }, BATTERY_LEVELS)).toEqual({
      reserveLevel: 20,
    });
    expect(withoutUnchanged({}, BATTERY_LEVELS)).toEqual({});
  });
});
