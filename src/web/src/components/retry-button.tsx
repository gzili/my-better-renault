import { Loader2, RotateCw } from "lucide-react";

import { Button } from "@/components/ui/button";

/** Refetches a section whose first load failed; busy while that refetch runs. */
export function RetryButton({ retrying, onRetry }: { retrying: boolean; onRetry: () => void }) {
  return (
    <Button variant="outline" className="h-11 min-w-24 px-4 text-base" disabled={retrying} onClick={onRetry}>
      {retrying ? (
        <Loader2 aria-hidden className="size-5 animate-spin" />
      ) : (
        <RotateCw aria-hidden className="size-5" />
      )}
      Retry
    </Button>
  );
}
