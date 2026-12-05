import { createContext, useContext, useSyncExternalStore } from "react";

import type { BlockingErrorCode } from "@/api/api-error";

export interface BlockedState {
  get: () => BlockingErrorCode | null;
  subscribe: (listener: () => void) => () => void;
  /** First code wins and is never cleared: only Reload (a full page load) leaves the blocked screen. */
  block: (code: BlockingErrorCode) => void;
}

/** One per app, created next to the query client whose caches report blocking errors to it. */
export function createBlockedState(): BlockedState {
  let code: BlockingErrorCode | null = null;
  const listeners = new Set<() => void>();
  return {
    get: () => code,
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    block: (next) => {
      if (code !== null) return;
      code = next;
      listeners.forEach((listener) => {
        listener();
      });
    },
  };
}

export const BlockedStateContext = createContext<BlockedState | null>(null);

export function useBlockedCode(): BlockingErrorCode | null {
  const state = useContext(BlockedStateContext);
  if (state === null) throw new Error("useBlockedCode needs a BlockedStateContext provider");
  return useSyncExternalStore(state.subscribe, state.get);
}
