import { mutationOptions, queryOptions } from "@tanstack/react-query";

import { api } from "@/api/client";
import { unwrap } from "@/api/unwrap";

export function hvacStatusQueryOptions() {
  return queryOptions({
    queryKey: ["hvac", "status"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/hvac/status", { signal })),
  });
}

export type HvacCommand = { action: "start"; temperature: number } | { action: "stop" };

export type HvacAction = HvacCommand["action"];

/** Resolves once Renault accepted the command; the car's confirmation comes from polling status. */
export function hvacCommandMutationOptions() {
  return mutationOptions({
    mutationFn: async (command: HvacCommand) => {
      switch (command.action) {
        case "start":
          await unwrap(api.POST("/api/hvac/start", { body: { temperature: command.temperature } }));
          return;
        case "stop":
          await unwrap(api.POST("/api/hvac/stop"));
          return;
      }
    },
  });
}
