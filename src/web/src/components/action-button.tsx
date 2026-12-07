import { Loader2, RotateCw, type LucideIcon } from "lucide-react";
import type { ComponentProps } from "react";

import { Button } from "@/components/ui/button";

export interface ActionButtonProps extends Omit<
  ComponentProps<typeof Button>,
  "className" | "size" | "disabled"
> {
  icon: LucideIcon;
  /** Disables the button and swaps its icon for the shared busy spinner. */
  busy: boolean;
}

/** A status card's action-slot button. One size everywhere, so the slot never shifts under the thumb. */
export function ActionButton({ icon: Icon, busy, children, ...props }: ActionButtonProps) {
  return (
    <Button className="h-11 min-w-24 px-4 text-base" disabled={busy} {...props}>
      {busy ? (
        <Loader2 aria-hidden className="size-5 motion-safe:animate-spin" />
      ) : (
        <Icon aria-hidden className="size-5" />
      )}
      {children}
    </Button>
  );
}

/** Refetches a card whose first load failed; busy while that refetch runs. */
export function RetryButton({ retrying, onRetry }: { retrying: boolean; onRetry: () => void }) {
  return (
    <ActionButton variant="outline" icon={RotateCw} busy={retrying} onClick={onRetry}>
      Retry
    </ActionButton>
  );
}
