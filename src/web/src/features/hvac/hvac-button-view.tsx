import type { CommandPhase } from "@/commands/command-phase";
import { ActionButton } from "@/components/action-button";
import { ModeFan2 } from "@/components/icons/mode-fan-2";
import { Skeleton } from "@/components/ui/skeleton";
import type { HvacStatusView } from "@/features/hvac/hvac-status";
import type { HvacAction, HvacCommand } from "@/features/hvac/queries";
import { cn } from "@/lib/utils";

export interface HvacButtonViewProps {
  status: HvacStatusView;
  phase: CommandPhase<HvacCommand>;
  /** Tapped; opens the drawer for the action the button offers. */
  onOpen: (action: HvacAction) => void;
}

/** The climate action in the action row: starts or stops, whichever the reported state allows. */
export function HvacButtonView({ status, phase, onOpen }: HvacButtonViewProps) {
  if (status.kind === "loading") return <Skeleton className="size-14 rounded-lg" />;

  // Without a status there is nothing to start or stop; the card explains and offers Retry.
  if (status.kind === "error") {
    return (
      <ActionButton aria-label="Climate" disabled>
        <FanIcon active={false} />
      </ActionButton>
    );
  }

  const active = status.status.state === "on";
  const busy = phase.kind === "sending" || phase.kind === "confirming";
  // In flight, the button belongs to the command: a poll that flips the state must not relabel it.
  const action = busy ? phase.command.action : active ? "stop" : "start";

  return (
    <ActionButton
      aria-label={action === "start" ? "Start climate" : "Stop climate"}
      busy={busy}
      onClick={() => {
        onOpen(action);
      }}
    >
      <FanIcon active={active} />
    </ActionButton>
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
