import { Zap } from "lucide-react";

import { ActionButton } from "@/components/action-button";
import { cn } from "@/lib/utils";

export interface BatteryLevelsButtonProps {
  /** Whether the levels card is open. */
  open: boolean;
  onOpenChange: (open: boolean) => void;
  saving: boolean;
}

/**
 * The battery levels action in the action row: shows and hides the levels card. Disabled only while
 * saving, which keeps the card open until the outcome shows in it. Never for missing levels: opening
 * the card is what loads them.
 */
export function BatteryLevelsButton({ open, onOpenChange, saving }: BatteryLevelsButtonProps) {
  return (
    <ActionButton
      aria-label="Battery levels"
      aria-expanded={open}
      busy={saving}
      onClick={() => {
        onOpenChange(!open);
      }}
    >
      <Zap
        aria-hidden
        className={cn("size-6 fill-current", open ? "text-foreground" : "text-muted-foreground")}
      />
    </ActionButton>
  );
}
