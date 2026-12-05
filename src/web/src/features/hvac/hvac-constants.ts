/** How long after Renault accepts a command the app waits for the car (docs/architecture.md#command-confirmation). */
export const CONFIRMATION_WINDOW_MS = 60_000;

/** The Start drawer's range, whole degrees (docs/product.md#drawers). Our UI's choice, not Renault's limit. */
export const MIN_TEMPERATURE = 18;
export const MAX_TEMPERATURE = 25;
/** Used when no temperature has been saved on this device. */
export const DEFAULT_TEMPERATURE = 21;
