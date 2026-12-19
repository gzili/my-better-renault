/** How long after Renault accepts a command the app waits for the car (docs/architecture.md#command-confirmation). */
export const CONFIRMATION_WINDOW_MS = 60_000;
/** Wait from one response (the command's, then each poll's) to the next poll (docs/architecture.md#command-confirmation). */
export const POLL_DELAY_MS = 5_000;
