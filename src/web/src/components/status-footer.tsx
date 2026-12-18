import type { StatusView } from "@/components/status-view";
import { Skeleton } from "@/components/ui/skeleton";
import { formatTimeAgo } from "@/lib/format-time-ago";

export interface StatusFooterProps {
  /** `lastUpdateTime` is the car's report time for this status. */
  status: StatusView<{ lastUpdateTime: string }>;
  now: Date;
  /** `stacked`: two lines under a border, closing a card. `inline`: one centred caption line. */
  layout?: "stacked" | "inline";
}

/** The car's report time and our last successful check. Absent until there is a status. */
export function StatusFooter({ status, now, layout = "stacked" }: StatusFooterProps) {
  if (status.kind === "error") return null;

  if (layout === "inline") {
    if (status.kind === "loading") return <Skeleton className="mx-auto h-4 w-64" />;
    return (
      // Halves don't wrap internally, so a narrow screen breaks the line at the dot.
      <p className="text-center text-xs text-muted-foreground">
        <span className="whitespace-nowrap">{`Reported ${formatTimeAgo(new Date(status.status.lastUpdateTime), now)}`}</span>
        {" · "}
        <span className="whitespace-nowrap">{`Checked ${formatTimeAgo(status.checkedAt, now)}`}</span>
      </p>
    );
  }

  return (
    <div className="flex flex-col gap-0.5 border-t pt-3">
      {status.kind === "loading" ? (
        <>
          <Skeleton className="h-4 w-40" />
          <Skeleton className="h-4 w-32" />
        </>
      ) : (
        <>
          <p className="text-xs text-muted-foreground">{`Last reported ${formatTimeAgo(new Date(status.status.lastUpdateTime), now)}`}</p>
          <p className="text-xs text-muted-foreground">{`Checked ${formatTimeAgo(status.checkedAt, now)}`}</p>
        </>
      )}
    </div>
  );
}
