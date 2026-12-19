import {
  hashKey,
  useMutation,
  useQueryClient,
  type DataTag,
  type QueryKey,
  type UseMutationOptions,
} from "@tanstack/react-query";
import { useCallback, useEffect, useReducer, useRef } from "react";

import { CONFIRMATION_WINDOW_MS, MIN_POLL_GAP_MS, POLL_PERIOD_MS } from "@/commands/command-constants";
import {
  commandReducer,
  INITIAL_COMMAND_STATE,
  toCommandPhase,
  type CommandEvent,
  type CommandState,
  type MatchesCommand,
  type ReportedStatus,
} from "@/commands/command-machine";
import type { CommandPhase } from "@/commands/command-phase";
import { toDisplayErrorCode } from "@/lib/error-copy";

/** What one kind of command sends, and the status that confirms it. */
export interface CommandDefinition<TCommand, TStatus extends ReportedStatus> {
  /** Resolves once Renault accepted the command. */
  mutationOptions: UseMutationOptions<void, Error, TCommand>;
  statusQueryKey: DataTag<QueryKey, TStatus | undefined, Error>;
  matchesCommand: MatchesCommand<TCommand, TStatus>;
}

export interface CommandControls<TCommand> {
  phase: CommandPhase<TCommand>;
  send: (command: TCommand) => void;
}

/**
 * Sends a command and confirms the outcome by polling its status
 * (docs/architecture.md#command-confirmation). Call it once per page and kind of command, and pass it
 * down: each call is its own state machine and polling loop.
 *
 * @param definition A module-level constant: a new object per render would restart the confirmation window.
 */
export function useCommand<TCommand, TStatus extends ReportedStatus>(
  definition: CommandDefinition<TCommand, TStatus>,
): CommandControls<TCommand> {
  const { mutationOptions, statusQueryKey, matchesCommand } = definition;
  const queryClient = useQueryClient();
  const [state, dispatch] = useReducer(
    (current: CommandState<TCommand>, event: CommandEvent<TCommand, TStatus>) =>
      commandReducer(current, event, matchesCommand),
    INITIAL_COMMAND_STATE,
  );
  const { mutateAsync } = useMutation(mutationOptions);
  /** When the last Renault call of this command started: the command itself, then each poll. */
  const lastCallStartedAt = useRef(0);

  // Every successful status fetch feeds the machine, whoever triggered it (poll, refresh FAB, Retry).
  useEffect(() => {
    const queryHash = hashKey(statusQueryKey);
    return queryClient.getQueryCache().subscribe((event) => {
      if (event.type !== "updated" || event.action.type !== "success" || event.query.queryHash !== queryHash)
        return;
      const status = queryClient.getQueryData<TStatus>(statusQueryKey);
      if (status !== undefined) dispatch({ type: "statusReceived", status });
    });
  }, [queryClient, statusQueryKey]);

  const confirming = state.kind === "confirming";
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
          .refetchQueries({ queryKey: statusQueryKey, exact: true }, { cancelRefetch: false })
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
  }, [confirming, queryClient, statusQueryKey]);

  const send = useCallback(
    (command: TCommand) => {
      const shown = queryClient.getQueryData<TStatus>(statusQueryKey);
      // Commands are only offered for a loaded status.
      if (shown === undefined) return;
      dispatch({ type: "started", command, lastUpdateTime: shown.lastUpdateTime });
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
    [queryClient, statusQueryKey, mutateAsync],
  );

  return { phase: toCommandPhase(state), send };
}
