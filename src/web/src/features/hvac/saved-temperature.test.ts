import { DEFAULT_TEMPERATURE } from "@/features/hvac/hvac-constants";
import { readSavedTemperature, saveTemperature } from "@/features/hvac/saved-temperature";

const KEY = "mbr.hvac.lastTemperature";

describe("saved temperature", () => {
  afterEach(() => {
    localStorage.clear();
    vi.restoreAllMocks();
  });

  it("reads back what was saved", () => {
    saveTemperature(23);

    expect(localStorage.getItem(KEY)).toBe("23");
    expect(readSavedTemperature()).toBe(23);
  });

  it("falls back to the default when nothing was saved", () => {
    expect(readSavedTemperature()).toBe(DEFAULT_TEMPERATURE);
  });

  it.each(["17", "26", "21.5", "warm", ""])("ignores the stored value %j", (value) => {
    localStorage.setItem(KEY, value);

    expect(readSavedTemperature()).toBe(DEFAULT_TEMPERATURE);
  });

  it("falls back to the default when storage is unavailable", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("blocked");
    });

    expect(readSavedTemperature()).toBe(DEFAULT_TEMPERATURE);
  });

  it("does not throw when storage refuses a write", () => {
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("blocked");
    });

    expect(() => {
      saveTemperature(22);
    }).not.toThrow();
  });
});
