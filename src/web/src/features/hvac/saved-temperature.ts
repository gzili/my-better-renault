import { DEFAULT_TEMPERATURE, MAX_TEMPERATURE, MIN_TEMPERATURE } from "@/features/hvac/hvac-constants";

const KEY = "mbr.hvac.lastTemperature";

/** The last temperature sent from this device, or the default when none (or an out-of-range one) is stored. */
export function readSavedTemperature(): number {
  try {
    const value = Number(localStorage.getItem(KEY) ?? Number.NaN);
    return Number.isInteger(value) && value >= MIN_TEMPERATURE && value <= MAX_TEMPERATURE
      ? value
      : DEFAULT_TEMPERATURE;
  } catch {
    // Storage can be blocked (private mode, site data off): the default still works.
    return DEFAULT_TEMPERATURE;
  }
}

export function saveTemperature(temperature: number): void {
  try {
    localStorage.setItem(KEY, String(temperature));
  } catch {
    // Not saving only costs the default next time.
  }
}
