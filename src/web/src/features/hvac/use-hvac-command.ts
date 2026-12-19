import { hashKey, useMutation, useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useReducer, useRef } from "react";

import { batteryStatusQueryOptions } from "@/features/battery/queries";
import { commandReducer, INITIAL_COMMAND_STATE, toCommandPhase } from "@/features/hvac/command-machine";
import type { CommandPhase } from "@/features/hvac/command-phase";
import { CONFIRMATION_WINDOW_MS, MIN_POLL_GAP_MS, POLL_PERIOD_MS } from "@/features/hvac/hvac-constants";
import {
  hvacCommandMutationOptions,
  hvacStatusQueryOptions,
  type HvacCommand,
} from "@/features/hvac/queries";
import { toDisplayErrorCode } from "@/lib/error-copy";

export interface HvacCommandControls {
  phase: CommandPhase;
  start: (temperature: number) => void;
  stop: () => void;
}

/**
 * Sends Start/Stop and confirms the outcome by polling HVAC status
 * (docs/architecture.md#command-confirmation). Call it once per page and pass it down:
 * each call is its own state machine and polling loop.
 */
export function useHvacCommand(): HvacCommandControls {
  const queryClient = useQueryClient();
  const [state, dispatch] = useReducer(commandReducer, INITIAL_COMMAND_STATE);
  const { mutateAsync } = useMutation(hvacCommandMutationOptions());
  /** When the last Renault call of this command started: the command itself, then each poll. */
  const lastCallStartedAt = useRef(0);

  // Every successful status fetch feeds the machine, whoever triggered it (poll, refresh FAB, Retry).
  useEffect(() => {
    const queryHash = hashKey(hvacStatusQueryOptions().queryKey);
    return queryClient.getQueryCache().subscribe((event) => {
      if (event.type !== "updated" || event.action.type !== "success" || event.query.queryHash !== queryHash)
        return;
      const status = queryClient.getQueryData(hvacStatusQueryOptions().queryKey);
      if (status !== undefined) dispatch({ type: "statusReceived", status });
    });
  }, [queryClient]);

  // Once per command: both end states are terminal (docs/architecture.md#frontend-data-fetching).
  // cancelRefetch: false joins a battery fetch already in flight instead of aborting it, which would waste its Renault request.
  const ended = state.phase === "confirmed" || state.phase === "unconfirmed";
  useEffect(() => {
    if (!ended) return;
    void queryClient.invalidateQueries(
      { queryKey: batteryStatusQueryOptions().queryKey, exact: true },
      { cancelRefetch: false },
    );
  }, [ended, queryClient]);

  const confirming = state.phase === "confirming";
  useEffect(() => {
    if (!confirming) return;
    let stopped = false;
    let pollTimer: ReturnType<typeof setTimeout> | undefined;
    // A setTimeout chain, not an interval: each wait is computed from the previous call's timing.
    // A slow call is mostly time spent waiting on Renault, so the floor after a response keeps Renault
    // requests apart after a slow call, and the period keeps a fast machine (or a faster client) from polling
    // more often. No catch-up: a slow call just means one fewer poll in the window.
    const schedulePoll = () => {
      const sinceStart = Date.now() - lastCallStartedAt.current;
      const wait = Math.max(MIN_POLL_GAP_MS, POLL_PERIOD_MS - sinceStart);
      pollTimer = setTimeout(() => {
        lastCallStartedAt.current = Date.now();
        // cancelRefetch: false joins a refresh already in flight; an abort would waste its Renault request.
        void queryClient
          .refetchQueries(
            { queryKey: hvacStatusQueryOptions().queryKey, exact: true },
            { cancelRefetch: false },
          )
          .then(() => {
            if (!stopped) schedulePoll();
          });
      }, wait);
    };
    schedulePoll();
    const windowTimer = setTimeout(() => {
      dispatch({ type: "windowElapsed" });
    }, CONFIRMATION_WINDOW_MS);
    return () => {
      stopped = true;
      clearTimeout(pollTimer);
      clearTimeout(windowTimer);
    };
  }, [confirming, queryClient]);

  const send = useCallback(
    (command: HvacCommand) => {
      const shown = queryClient.getQueryData(hvacStatusQueryOptions().queryKey);
      // Start and Stop are only offered for a loaded status.
      if (shown === undefined) return;
      dispatch({ type: "started", action: command.action, lastUpdateTime: shown.lastUpdateTime });
      lastCallStartedAt.current = Date.now();
      mutateAsync(command).then(
        () => {
          dispatch({ type: "accepted" });
        },
        (error: unknown) => {
          dispatch({ type: "rejected", code: toDisplayErrorCode(error) });
        },
      );
    },
    [queryClient, mutateAsync],
  );

  const start = useCallback(
    (temperature: number) => {
      send({ action: "start", temperature });
    },
    [send],
  );
  const stop = useCallback(() => {
    send({ action: "stop" });
  }, [send]);

  return { phase: toCommandPhase(state), start, stop };
}
