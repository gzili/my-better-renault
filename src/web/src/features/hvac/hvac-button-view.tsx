import { Loader2 } from "lucide-react";

import { ModeFan2 } from "@/components/icons/mode-fan-2";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import type { CommandPhase, HvacAction } from "@/features/hvac/command-phase";
import type { HvacStatusView } from "@/features/hvac/hvac-status";
import { cn } from "@/lib/utils";

export interface HvacButtonViewProps {
  status: HvacStatusView;
  command: CommandPhase;
  /** Tapped; opens the drawer for the action the button offers. */
  onOpen: (action: HvacAction) => void;
}

/** The climate action in the action row: starts or stops, whichever the reported state allows. */
export function HvacButtonView({ status, command, onOpen }: HvacButtonViewProps) {
  if (status.kind === "loading") return <Skeleton className="size-14 rounded-lg" />;

  // Without a status there is nothing to start or stop; the card explains and offers Retry.
  if (status.kind === "error") {
    return (
      <Button variant="outline" className="size-14" aria-label="Climate" disabled>
        <FanIcon active={false} />
      </Button>
    );
  }

  const active = status.status.state === "on";
  const busy = command.phase === "sending" || command.phase === "confirming";
  // In flight, the button belongs to the command: a poll that flips the state must not relabel it.
  const action = busy ? command.action : active ? "stop" : "start";

  return (
    <Button
      variant="outline"
      // Full opacity while busy: dimming means unavailable.
      className={cn("size-14", busy && "disabled:opacity-100")}
      aria-label={action === "start" ? "Start climate" : "Stop climate"}
      disabled={busy}
      onClick={() => {
        onOpen(action);
      }}
    >
      {busy ? <Loader2 aria-hidden className="size-6 animate-spin" /> : <FanIcon active={active} />}
    </Button>
  );
}

function FanIcon({ active }: { active: boolean }) {
  return (
    <ModeFan2
      aria-hidden
      className={cn(
        "size-6",
        active ? "animate-spin text-active [animation-duration:4s]" : "text-muted-foreground",
      )}
    />
  );
}
