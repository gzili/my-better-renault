import { useQuery, type UseQueryResult } from "@tanstack/react-query";

import { HvacControlView, type HvacStatus, type HvacStatusView } from "@/features/hvac/hvac-control-view";
import { hvacStatusQueryOptions } from "@/features/hvac/queries";
import { toDisplayErrorCode } from "@/lib/error-copy";
import { useNow } from "@/lib/use-now";

export function HvacControl() {
  const query = useQuery(hvacStatusQueryOptions());
  const now = useNow();

  return (
    <HvacControlView
      status={toStatusView(query)}
      command={{ phase: "idle" }}
      now={now}
      // M7 opens the Start/Stop drawers from here.
      onOpen={() => undefined}
      onRetry={() => {
        void query.refetch();
      }}
    />
  );
}

// openapi-fetch types a success body as possibly undefined.
function toStatusView(query: UseQueryResult<HvacStatus | undefined>): HvacStatusView {
  // TanStack keeps the last data when a refetch fails, so data and error can coexist.
  const code = query.isError ? toDisplayErrorCode(query.error) : null;
  if (query.data !== undefined) {
    return {
      kind: "loaded",
      status: query.data,
      checkedAt: new Date(query.dataUpdatedAt),
      refreshError: code ?? undefined,
    };
  }
  // A blocking code renders as loading for the one render before the blocked screen replaces the page.
  if (code === null) return { kind: "loading" };
  return { kind: "error", code, retrying: query.isFetching };
}
