import { QueryClientProvider } from "@tanstack/react-query";
import { render } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";

import { BlockedStateContext, createBlockedState } from "@/app/blocked-state";
import { createQueryClient } from "@/app/query-client";

/** The providers main.tsx mounts, fresh per test, with the production query client defaults. */
export function renderWithAppProviders(ui: ReactNode) {
  const blockedState = createBlockedState();
  const queryClient = createQueryClient({ onBlocked: blockedState.block });
  const result = render(
    <BlockedStateContext value={blockedState}>
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>{ui}</MemoryRouter>
      </QueryClientProvider>
    </BlockedStateContext>,
  );
  return { ...result, queryClient };
}
