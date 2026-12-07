import { queryOptions } from "@tanstack/react-query";

import { api } from "@/api/client";
import { unwrap } from "@/api/unwrap";

export function batteryStatusQueryOptions() {
  return queryOptions({
    queryKey: ["battery", "status"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/battery/status", { signal })),
  });
}
