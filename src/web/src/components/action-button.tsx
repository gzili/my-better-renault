import { Loader2 } from "lucide-react";
import type { ComponentProps } from "react";

import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";

export interface ActionButtonProps extends Omit<ComponentProps<typeof Button>, "variant" | "size"> {
  /** The button has no text, so it needs a name. */
  "aria-label": string;
  /** A command is in flight: the icon (`children`) gives way to a spinner. */
  busy?: boolean;
}

/** An icon button in the action row. */
export function ActionButton({ busy = false, disabled, className, children, ...props }: ActionButtonProps) {
  return (
    <Button
      {...props}
      variant="outline"
      // Full opacity while busy: dimming means unavailable.
      className={cn("size-14", busy && "disabled:opacity-100", className)}
      disabled={busy || disabled}
    >
      {busy ? <Loader2 aria-hidden className="size-6 animate-spin" /> : children}
    </Button>
  );
}
