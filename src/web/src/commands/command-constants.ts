/** How long after Renault accepts a command the app waits for the car (docs/architecture.md#command-confirmation). */
export const CONFIRMATION_WINDOW_MS = 60_000;
/** Target time from one confirmation poll's start to the next (docs/architecture.md#command-confirmation). */
export const POLL_PERIOD_MS = 5_000;
/** Minimum pause after a poll's response, which is when Renault was last asked. */
export const MIN_POLL_GAP_MS = 2_500;
