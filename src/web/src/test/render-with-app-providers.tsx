import { QueryClientProvider } from "@tanstack/react-query";
import { render, renderHook } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";

import { BlockedStateContext, createBlockedState } from "@/app/blocked-state";
import { createQueryClient } from "@/app/query-client";

/** The providers main.tsx mounts, fresh per test, with the production query client defaults. */
function createAppProviders() {
  const blockedState = createBlockedState();
  const queryClient = createQueryClient({ onBlocked: blockedState.block });
  function AppProviders({ children }: { children: ReactNode }) {
    return (
      <BlockedStateContext value={blockedState}>
        <QueryClientProvider client={queryClient}>
          <MemoryRouter>{children}</MemoryRouter>
        </QueryClientProvider>
      </BlockedStateContext>
    );
  }
  return { AppProviders, blockedState, queryClient };
}

export function renderWithAppProviders(ui: ReactNode) {
  const { AppProviders, blockedState, queryClient } = createAppProviders();
  return { ...render(ui, { wrapper: AppProviders }), blockedState, queryClient };
}

export function renderHookWithAppProviders<Result>(hook: () => Result) {
  const { AppProviders, blockedState, queryClient } = createAppProviders();
  return { ...renderHook(hook, { wrapper: AppProviders }), blockedState, queryClient };
}
