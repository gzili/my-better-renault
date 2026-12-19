import { RotateCw } from "lucide-react";

import { Button } from "@/components/ui/button";
import { Spinner } from "@/components/ui/spinner";

export interface RefreshFabViewProps {
  /** Any fetch is in flight, confirmation polls included. */
  refreshing: boolean;
  onRefresh: () => void;
}

/** Refetches everything. Never disabled: a tap while refreshing joins the in-flight fetch. */
export function RefreshFabView({ refreshing, onRefresh }: RefreshFabViewProps) {
  return (
    // Shares PageColumn's width, so the button sits at the column's edge on wide screens.
    <div className="pointer-events-none fixed inset-x-0 bottom-[calc(1rem+env(safe-area-inset-bottom))] mx-auto flex w-full max-w-[480px] justify-end px-4">
      <Button
        variant="secondary"
        aria-label="Refresh"
        className="pointer-events-auto size-14 border-border shadow-lg"
        onClick={onRefresh}
      >
        {refreshing ? (
          <Spinner aria-hidden className="size-6" />
        ) : (
          <RotateCw aria-hidden className="size-6" />
        )}
      </Button>
    </div>
  );
}
