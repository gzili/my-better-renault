import { mutationOptions, queryOptions } from "@tanstack/react-query";

import { api } from "@/api/client";
import type { components } from "@/api/schema";
import { unwrap } from "@/api/unwrap";

export function batteryStatusQueryOptions() {
  return queryOptions({
    queryKey: ["battery", "status"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/battery/status", { signal })),
  });
}

export function batteryLevelsQueryOptions() {
  return queryOptions({
    queryKey: ["battery", "levels"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/battery/levels", { signal })),
    // Only the open card uses this query. By default TanStack would drop the levels five minutes after the
    // card closes, and reopening it would fetch again.
    gcTime: Infinity,
  });
}

/** Both levels, always: Renault's request takes no less. */
export type SetBatteryLevels = components["schemas"]["SetBatteryLevelsRequest"];

/** Resolves once Renault accepted the levels; the car's confirmation comes from polling them. */
export function setBatteryLevelsMutationOptions() {
  return mutationOptions({
    mutationFn: async (levels: SetBatteryLevels) => {
      await unwrap(api.PUT("/api/battery/levels", { body: levels }));
    },
  });
}
