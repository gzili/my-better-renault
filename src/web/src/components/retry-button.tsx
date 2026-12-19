import { RotateCw } from "lucide-react";

import { Button } from "@/components/ui/button";
import { Spinner } from "@/components/ui/spinner";

/** Refetches a section whose first load failed; busy while that refetch runs. */
export function RetryButton({ retrying, onRetry }: { retrying: boolean; onRetry: () => void }) {
  return (
    <Button variant="outline" className="h-11 min-w-24 px-4 text-base" disabled={retrying} onClick={onRetry}>
      {retrying ? <Spinner aria-hidden className="size-5" /> : <RotateCw aria-hidden className="size-5" />}
      Retry
    </Button>
  );
}
