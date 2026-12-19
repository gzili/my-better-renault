import type { StatusView } from "@/components/status-view";
import { Skeleton } from "@/components/ui/skeleton";
import { formatTimeAgo } from "@/lib/format-time-ago";

export interface StatusFooterProps {
  /** `lastUpdateTime` is the car's report time for this status. */
  status: StatusView<{ lastUpdateTime: string }>;
  now: Date;
  /**
   * `stacked`: two lines under a border, closing a card. `checkedOnly`: the same without the report time.
   * `inline`: one centred caption line.
   */
  layout?: "stacked" | "checkedOnly" | "inline";
}

/** The car's report time and our last successful check. Absent until there is a status. */
export function StatusFooter({ status, now, layout = "stacked" }: StatusFooterProps) {
  if (status.kind === "error") return null;

  const times =
    status.kind === "loading"
      ? null
      : {
          reported: `Reported ${formatTimeAgo(new Date(status.status.lastUpdateTime), now)}`,
          checked: `Checked ${formatTimeAgo(status.checkedAt, now)}`,
        };

  if (layout === "inline") {
    if (times === null) return <Skeleton className="mx-auto h-4 w-64" />;
    return (
      // Halves don't wrap internally, so a narrow screen breaks the line at the dot.
      <p className="text-center text-xs text-muted-foreground">
        <span className="whitespace-nowrap">{times.reported}</span>
        {" · "}
        <span className="whitespace-nowrap">{times.checked}</span>
      </p>
    );
  }

  return (
    <div className="flex flex-col gap-0.5 border-t pt-3">
      {times === null ? (
        <>
          {layout === "stacked" ? <Skeleton className="h-4 w-40" /> : null}
          <Skeleton className="h-4 w-32" />
        </>
      ) : (
        <>
          {layout === "stacked" ? <p className="text-xs text-muted-foreground">{times.reported}</p> : null}
          <p className="text-xs text-muted-foreground">{times.checked}</p>
        </>
      )}
    </div>
  );
}
