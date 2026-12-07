import type { StatusView } from "@/components/status-view";
import { Skeleton } from "@/components/ui/skeleton";
import { formatTimeAgo } from "@/lib/format-time-ago";

export interface StatusFooterProps {
  /** `lastUpdateTime` is the car's report time for this status, `null` when Renault left it out. */
  status: StatusView<{ lastUpdateTime: string | null }>;
  now: Date;
}

/** "Last reported" (the car's time) and "Checked" (our last successful fetch). Absent until there is a status. */
export function StatusFooter({ status, now }: StatusFooterProps) {
  if (status.kind === "error") return null;
  return (
    <div className="flex flex-col gap-0.5 border-t pt-3">
      {status.kind === "loading" ? (
        <>
          <Skeleton className="h-4 w-40 motion-reduce:animate-none" />
          <Skeleton className="h-4 w-32 motion-reduce:animate-none" />
        </>
      ) : (
        <>
          {status.status.lastUpdateTime === null ? null : (
            <p className="text-xs text-muted-foreground">{`Last reported ${formatTimeAgo(new Date(status.status.lastUpdateTime), now)}`}</p>
          )}
          <p className="text-xs text-muted-foreground">{`Checked ${formatTimeAgo(status.checkedAt, now)}`}</p>
        </>
      )}
    </div>
  );
}
