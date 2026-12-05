import {
  AirVent,
  CircleAlert,
  Loader2,
  Play,
  RotateCw,
  Square,
  TriangleAlert,
  type LucideIcon,
} from "lucide-react";
import { useId } from "react";

import type { components } from "@/api/schema";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import type { CommandPhase, HvacAction } from "@/features/hvac/command-phase";
import { CONFIRMATION_WINDOW_MS } from "@/features/hvac/hvac-constants";
import { errorCopy, type DisplayErrorCode } from "@/lib/error-copy";
import { formatTemperature } from "@/lib/format-temperature";
import { formatTimeAgo } from "@/lib/format-time-ago";
import { cn } from "@/lib/utils";

export type HvacStatus = components["schemas"]["HvacStatusResponse"];

export type HvacStatusView =
  | { kind: "loading" }
  /** The first load failed: there is no status to show. */
  | { kind: "error"; code: DisplayErrorCode; retrying: boolean }
  /** `checkedAt` is the last successful fetch; `refreshError` is set while the latest one failed. */
  | { kind: "loaded"; status: HvacStatus; checkedAt: Date; refreshError?: DisplayErrorCode };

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
  const checkError =
    status.kind === "error" ? status.code : status.kind === "loaded" ? status.refreshError : undefined;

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
          {checkError ? (
            <MessageAlert
              kind="alert"
              variant="destructive"
              title="Last check failed"
              description={errorCopy(checkError)}
            />
          ) : null}

          {status.kind === "error" ? null : (
            <div className="flex flex-col gap-0.5 border-t pt-3">
              <Footer status={status} now={now} />
            </div>
          )}
        </CardContent>
      </Card>
      <p role="status" className="sr-only">
        {announcement(command, status)}
      </p>
    </section>
  );
}

function StateLine({ status }: { status: Exclude<HvacStatusView, { kind: "loading" }> }) {
  // CSS uppercase, not capitalised text: screen readers would spell out "ON" letter by letter.
  const className = "text-xl leading-7 font-semibold tracking-wide uppercase";
  if (status.kind === "error") return <p className={className}>Unavailable</p>;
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

const ACTION_BUTTON = "h-11 min-w-24 px-4 text-base";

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
  if (status.kind === "error") {
    return (
      <Button variant="outline" className={ACTION_BUTTON} disabled={status.retrying} onClick={onRetry}>
        <ButtonIcon icon={RotateCw} busy={status.retrying} />
        Retry
      </Button>
    );
  }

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
    <Button
      variant={action === "start" ? "default" : "outline"}
      className={ACTION_BUTTON}
      disabled={busy}
      onClick={onOpen}
    >
      <ButtonIcon icon={action === "start" ? Play : Square} busy={busy} />
      {action === "start" ? "Start" : "Stop"}
    </Button>
  );
}

function ButtonIcon({ icon: Icon, busy }: { icon: LucideIcon; busy: boolean }) {
  return busy ? (
    <Loader2 aria-hidden className="size-5 motion-safe:animate-spin" />
  ) : (
    <Icon aria-hidden className="size-5" />
  );
}

function Footer({ status, now }: { status: Exclude<HvacStatusView, { kind: "error" }>; now: Date }) {
  if (status.kind === "loading") {
    return (
      <>
        <Skeleton className="h-4 w-40 motion-reduce:animate-none" />
        <Skeleton className="h-4 w-32 motion-reduce:animate-none" />
      </>
    );
  }
  const { lastUpdateTime } = status.status;
  return (
    <>
      {lastUpdateTime === null ? null : (
        <p className="text-xs text-muted-foreground">{`Last reported ${formatTimeAgo(new Date(lastUpdateTime), now)}`}</p>
      )}
      <p className="text-xs text-muted-foreground">{`Checked ${formatTimeAgo(status.checkedAt, now)}`}</p>
    </>
  );
}

type CommandMessage =
  | { kind: "progress"; text: string }
  | { kind: "alert"; variant: "warning" | "destructive"; title: string; description: string };

function MessageAlert({ variant, title, description }: Extract<CommandMessage, { kind: "alert" }>) {
  const Icon = variant === "warning" ? TriangleAlert : CircleAlert;
  return (
    // No role="alert": the view's polite live region already announces command outcomes, and an
    // assertive alert would read them twice. A failed check is shown, not announced.
    <Alert variant={variant} role={undefined}>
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

const percent = new Intl.NumberFormat("en", { maximumFractionDigits: 1 });

function unconfirmedCopy(status: HvacStatusView): string {
  const base = `Renault accepted the command, but the car hasn't reported back within ${CONFIRMATION_WINDOW_MS / 1000} s. The status shown may be out of date — refresh to check.`;
  const threshold = status.kind === "loaded" ? status.status.socThreshold : null;
  return threshold === null
    ? base
    : `${base} If the battery is at or below ${percent.format(threshold)}%, the car may refuse climate control.`;
}

function announcement(command: CommandPhase, status: HvacStatusView): string {
  if (command.phase === "confirmed") {
    return command.action === "start" ? "Climate control is on" : "Climate control is off";
  }
  const message = commandMessage(command, status);
  if (message === null) return "";
  return message.kind === "progress" ? message.text : `${message.title}. ${message.description}`;
}
