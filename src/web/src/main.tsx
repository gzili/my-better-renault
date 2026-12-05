import { QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router";

import { App } from "@/app/app";
import { BlockedStateContext, createBlockedState } from "@/app/blocked-state";
import { createQueryClient } from "@/app/query-client";

import "@/index.css";

const rootElement = document.getElementById("root");
if (rootElement === null) {
  throw new Error("Missing #root element");
}

const blockedState = createBlockedState();
const queryClient = createQueryClient({ onBlocked: blockedState.block });

createRoot(rootElement).render(
  <StrictMode>
    <BlockedStateContext value={blockedState}>
      <QueryClientProvider client={queryClient}>
        <BrowserRouter>
          <App />
        </BrowserRouter>
      </QueryClientProvider>
    </BlockedStateContext>
  </StrictMode>,
);
