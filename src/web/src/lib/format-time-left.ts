/**
 * "1 h 25 min left"; `null` when no time is left. Rounded up: never promise the car is done sooner
 * than it is.
 */
export function formatTimeLeft(minutes: number): string | null {
  if (minutes <= 0) return null;
  const whole = Math.ceil(minutes);
  const hours = Math.floor(whole / 60);
  const rest = whole % 60;
  if (hours === 0) return `${rest} min left`;
  return rest === 0 ? `${hours} h left` : `${hours} h ${rest} min left`;
}
