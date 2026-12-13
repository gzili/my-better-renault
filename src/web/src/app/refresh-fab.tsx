import { useIsFetching, useQueryClient } from "@tanstack/react-query";

import { RefreshFabView } from "@/app/refresh-fab-view";

export function RefreshFab() {
  const queryClient = useQueryClient();
  const refreshing = useIsFetching() > 0;

  return (
    <RefreshFabView
      refreshing={refreshing}
      onRefresh={() => {
        // Every query on the page, so app/ needs no feature imports. cancelRefetch: false joins an
        // in-flight fetch (a confirmation poll) instead of aborting it, which would waste its Renault request.
        void queryClient.refetchQueries({ type: "active" }, { cancelRefetch: false });
      }}
    />
  );
}
