import { queryOptions } from "@tanstack/react-query";

import { api } from "@/api/client";
import { unwrap } from "@/api/unwrap";

export function hvacStatusQueryOptions() {
  return queryOptions({
    queryKey: ["hvac", "status"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/hvac/status", { signal })),
  });
}
