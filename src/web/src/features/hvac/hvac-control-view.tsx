import { AirVent, CircleAlert, Play, Square, TriangleAlert } from "lucide-react";
import { useId } from "react";

import type { components } from "@/api/schema";
import { ActionButton, RetryButton } from "@/components/action-button";
import { CheckFailedAlert } from "@/components/check-failed-alert";
import { StatusFooter } from "@/components/status-footer";
import type { StatusView } from "@/components/status-view";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Card, CardContent } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import type { CommandPhase, HvacAction } from "@/features/hvac/command-phase";
import { CONFIRMATION_WINDOW_MS } from "@/features/hvac/hvac-constants";
import { errorCopy } from "@/lib/error-copy";
import { formatPercent } from "@/lib/format-percent";
import { formatTemperature } from "@/lib/format-temperature";
import { cn } from "@/lib/utils";

export type HvacStatus = components["schemas"]["HvacStatusResponse"];

export type HvacStatusView = StatusView<HvacStatus>;

export interface HvacControlViewProps {
  status: HvacStatusView;
  command: CommandPhase;
  now: Date;
  /** Start or Stop tapped; the shell opens the drawer matching the reported state. */
  onOpen: () => void;
  onRetry: () => void;
}

export function HvacControlView({ status, command, now, onOpen, onRetry }: HvacControlViewProps) {
  const headingId = useId();
  const loading = status.kind === "loading";
  const message = commandMessage(command, status);

  return (
    <section aria-labelledby={headingId} aria-busy={loading || undefined}>
      <Card>
        <CardContent className="flex flex-col gap-3">
          <h2 id={headingId} className="flex items-center gap-2 text-base font-medium">
            <AirVent aria-hidden className="size-5" />
            Climate control
          </h2>

          {/* Fixed height in every state, so the action button never moves. */}
          <div className="flex items-center justify-between gap-4">
            {loading ? (
              <>
                <div className="flex flex-col gap-1">
                  <Skeleton className="h-7 w-20 motion-reduce:animate-none" />
                  <Skeleton className="h-6 w-28 motion-reduce:animate-none" />
                </div>
                <Skeleton className="h-11 w-24 motion-reduce:animate-none" />
              </>
            ) : (
              <>
                <div className="flex flex-col gap-1">
                  <StateLine status={status} />
                  <p className="text-base">
                    {`Outside ${formatTemperature(status.kind === "loaded" ? status.status.outsideTemperature : null)}`}
                  </p>
                </div>
                <ActionSlot status={status} command={command} onOpen={onOpen} onRetry={onRetry} />
              </>
            )}
          </div>

          {message?.kind === "progress" ? (
            <p className="text-sm text-muted-foreground">{message.text}</p>
          ) : null}
          {message?.kind === "alert" ? <MessageAlert {...message} /> : null}
          <CheckFailedAlert status={status} />
          <StatusFooter status={status} now={now} />
        </CardContent>
      </Card>
    </section>
  );
}

function StateLine({ status }: { status: Exclude<HvacStatusView, { kind: "loading" }> }) {
  // CSS uppercase, not capitalised text: screen readers would spell out "ON" letter by letter.
  const className = "text-xl leading-7 font-semibold tracking-wide uppercase";
  if (status.kind === "error") return <p className={className}>N/A</p>;
  switch (status.status.state) {
    case "on":
      return (
        <p className={cn(className, "flex items-center gap-2 text-active")}>
          <span>On</span>
          <span aria-hidden className="relative flex size-2.5">
            <span className="absolute size-full rounded-full bg-active opacity-75 motion-safe:animate-ping" />
            <span className="relative size-2.5 rounded-full bg-active" />
          </span>
        </p>
      );
    case "off":
      return <p className={className}>Off</p>;
    case "unknown":
      return <p className={className}>Unknown</p>;
  }
}

function ActionSlot({
  status,
  command,
  onOpen,
  onRetry,
}: {
  status: Exclude<HvacStatusView, { kind: "loading" }>;
  command: CommandPhase;
  onOpen: () => void;
  onRetry: () => void;
}) {
  if (status.kind === "error") return <RetryButton retrying={status.retrying} onRetry={onRetry} />;

  // In flight, the button belongs to the command: a poll that flips the state must not relabel it.
  if (command.phase === "sending" || command.phase === "confirming") {
    return <CommandButton action={command.action} busy onOpen={onOpen} />;
  }

  switch (status.status.state) {
    case "off":
      return <CommandButton action="start" busy={false} onOpen={onOpen} />;
    case "on":
      return <CommandButton action="stop" busy={false} onOpen={onOpen} />;
    case "unknown":
      return null;
  }
}

function CommandButton({ action, busy, onOpen }: { action: HvacAction; busy: boolean; onOpen: () => void }) {
  return (
    <ActionButton
      variant={action === "start" ? "default" : "outline"}
      icon={action === "start" ? Play : Square}
      busy={busy}
      onClick={onOpen}
    >
      {action === "start" ? "Start" : "Stop"}
    </ActionButton>
  );
}

type CommandMessage =
  | { kind: "progress"; text: string }
  | { kind: "alert"; variant: "warning" | "destructive"; title: string; description: string };

function MessageAlert({ variant, title, description }: Extract<CommandMessage, { kind: "alert" }>) {
  const Icon = variant === "warning" ? TriangleAlert : CircleAlert;
  return (
    <Alert variant={variant}>
      <Icon aria-hidden />
      <AlertTitle>{title}</AlertTitle>
      <AlertDescription>{description}</AlertDescription>
    </Alert>
  );
}

function commandMessage(command: CommandPhase, status: HvacStatusView): CommandMessage | null {
  switch (command.phase) {
    case "idle":
    case "confirmed":
      return null;
    case "sending":
      return { kind: "progress", text: "Sending command…" };
    case "confirming":
      return { kind: "progress", text: "Waiting for the car…" };
    case "unconfirmed":
      return {
        kind: "alert",
        variant: "warning",
        title: "Not confirmed by the car",
        description: unconfirmedCopy(status),
      };
    case "failed":
      return {
        kind: "alert",
        variant: "destructive",
        title: `${command.action === "start" ? "Start" : "Stop"} failed`,
        description: errorCopy(command.code),
      };
  }
}

function unconfirmedCopy(status: HvacStatusView): string {
  const base = `Renault accepted the command, but the car hasn't reported back within ${CONFIRMATION_WINDOW_MS / 1000} s. The status shown may be out of date — refresh to check.`;
  const threshold = status.kind === "loaded" ? status.status.socThreshold : null;
  return threshold === null
    ? base
    : `${base} If the battery is at or below ${formatPercent(threshold)}, the car may refuse climate control.`;
}
