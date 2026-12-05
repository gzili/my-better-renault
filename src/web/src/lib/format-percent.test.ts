import { formatPercent } from "@/lib/format-percent";

describe("formatPercent", () => {
  it.each([
    [15, "15%"],
    [12.5, "12.5%"],
    [14.96, "15%"],
    [0, "0%"],
  ])("formats %d as %j", (value, expected) => {
    expect(formatPercent(value)).toBe(expected);
  });
});
