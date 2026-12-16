import { formatTimeLeft } from "@/lib/format-time-left";

describe("formatTimeLeft", () => {
  it.each([
    [85, "1 h 25 min left"],
    [60, "1 h left"],
    [59, "59 min left"],
    [1, "1 min left"],
    [26 * 60 + 1, "26 h 1 min left"],
  ])("formats %d minutes as %j", (minutes, expected) => {
    expect(formatTimeLeft(minutes)).toBe(expected);
  });

  it("rounds up to the whole minute, never promising an earlier end", () => {
    expect(formatTimeLeft(0.4)).toBe("1 min left");
    expect(formatTimeLeft(59.5)).toBe("1 h left");
  });

  it("is null when no time is left", () => {
    expect(formatTimeLeft(0)).toBeNull();
    expect(formatTimeLeft(-5)).toBeNull();
  });
});
