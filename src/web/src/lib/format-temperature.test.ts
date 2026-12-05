import { formatTemperature } from "@/lib/format-temperature";

describe("formatTemperature", () => {
  it.each([
    [-5, "-5 °C"],
    [0, "0 °C"],
    [3.5, "3.5 °C"],
    [21.04, "21 °C"],
    [-0.04, "0 °C"],
    [12345, "12345 °C"],
  ])("formats %d as %j", (value, expected) => {
    expect(formatTemperature(value)).toBe(expected);
  });

  it("renders a missing value as a dash", () => {
    expect(formatTemperature(null)).toBe("—");
  });
});
