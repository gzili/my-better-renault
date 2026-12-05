import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { HvacControlView, type HvacControlViewProps } from "@/features/hvac/hvac-control-view";
import { hvacControlExamples } from "@/features/hvac/hvac-control-view.examples";
import type { DisplayErrorCode } from "@/lib/error-copy";

type Example = keyof typeof hvacControlExamples;

function renderExample(name: Example, overrides: Partial<HvacControlViewProps> = {}) {
  const onOpen = vi.fn();
  const onRetry = vi.fn();
  const result = render(
    <HvacControlView {...hvacControlExamples[name]} onOpen={onOpen} onRetry={onRetry} {...overrides} />,
  );
  return { ...result, onOpen, onRetry };
}

const section = () => screen.getByRole("region", { name: "Climate control" });

// Title and description are separate elements of one alert box.
const expectAlert = (title: string, description: string) => {
  const titleElement = screen.getByText(title);
  expect(titleElement.parentElement).toContainElement(screen.getByText(description));
};

const UNCONFIRMED =
  "Renault accepted the command, but the car hasn't reported back within 60 s. The status shown may be out of date — refresh to check.";
const THRESHOLD = "If the battery is at or below 15%, the car may refuse climate control.";

describe("HvacControlView", () => {
  it.each(Object.keys(hvacControlExamples) as Example[])(
    "renders %s without accessibility violations",
    async (name) => {
      const { container } = renderExample(name);
      expect(await axe(container)).toHaveNoViolations();
    },
  );

  describe("status", () => {
    it("shows a busy skeleton with the real heading while loading", () => {
      renderExample("loading");

      expect(section()).toHaveAttribute("aria-busy", "true");
      expect(screen.getByRole("heading", { name: "Climate control" })).toBeInTheDocument();
      expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows off with the outside temperature and both times, and Start opens the drawer", async () => {
      const { onOpen } = renderExample("off");

      expect(section()).not.toHaveAttribute("aria-busy");
      expect(screen.getByText("Off")).toBeInTheDocument();
      expect(screen.getByText("Outside -5 °C")).toBeInTheDocument();
      expect(screen.getByText("Last reported 4 minutes ago")).toBeInTheDocument();
      expect(screen.getByText("Checked less than a minute ago")).toBeInTheDocument();

      await userEvent.click(screen.getByRole("button", { name: "Start" }));
      expect(onOpen).toHaveBeenCalledOnce();
    });

    it("shows on, and Stop opens the drawer", async () => {
      const { onOpen } = renderExample("on");

      expect(screen.getByText("On")).toBeInTheDocument();
      await userEvent.click(screen.getByRole("button", { name: "Stop" }));
      expect(onOpen).toHaveBeenCalledOnce();
    });

    it("formats old times in days", () => {
      renderExample("offLongAgo");

      expect(screen.getByText("Last reported 2 days ago")).toBeInTheDocument();
      expect(screen.getByText("Checked yesterday")).toBeInTheDocument();
    });

    it("shows a dash for a missing temperature and omits a missing report time", () => {
      renderExample("offMissingFields");

      expect(screen.getByText("Outside —")).toBeInTheDocument();
      expect(screen.queryByText(/Last reported/)).not.toBeInTheDocument();
    });

    it("offers no command for an unknown state", () => {
      renderExample("unknown");

      expect(screen.getByText("Unknown")).toBeInTheDocument();
      expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows the failed first load with Retry, which refetches", async () => {
      const { onRetry } = renderExample("noStatus");

      expect(screen.getByText("Unavailable")).toBeInTheDocument();
      expect(screen.getByText("Outside —")).toBeInTheDocument();
      expectAlert("Last check failed", "Couldn't reach the car through Renault.");
      expect(screen.queryByText(/Checked/)).not.toBeInTheDocument();

      await userEvent.click(screen.getByRole("button", { name: "Retry" }));
      expect(onRetry).toHaveBeenCalledOnce();
    });

    it("disables Retry while retrying and keeps the last error", () => {
      renderExample("noStatusRetrying");

      expect(screen.getByRole("button", { name: "Retry" })).toBeDisabled();
      expectAlert("Last check failed", "Couldn't reach the car through Renault.");
    });

    it("keeps the loaded status and the last successful check time when a refresh fails", () => {
      renderExample("onLastCheckFailed");

      expect(screen.getByText("On")).toBeInTheDocument();
      expect(screen.getByText("Checked 6 minutes ago")).toBeInTheDocument();
      expectAlert("Last check failed", "Couldn't reach the car through Renault.");
      expect(screen.getByRole("button", { name: "Stop" })).toBeEnabled();
    });
  });

  describe("command phases", () => {
    it("shows sending with the action's button disabled", () => {
      renderExample("sendingStart");

      expect(screen.getByText("Off")).toBeInTheDocument();
      expect(screen.getByText("Sending command…")).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Start" })).toBeDisabled();
    });

    it("shows confirming with the action's button disabled", () => {
      renderExample("confirmingStop");

      expect(screen.getByText("Waiting for the car…")).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Stop" })).toBeDisabled();
    });

    it("labels the in-flight button by the action, not by the reported state", () => {
      renderExample("sendingStart", { status: hvacControlExamples.on.status });

      expect(screen.getByText("On")).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Start" })).toBeDisabled();
    });

    it("keeps the in-flight button when a poll reports an unknown state", () => {
      renderExample("confirmingStop", { status: hvacControlExamples.unknown.status });

      expect(screen.getByRole("button", { name: "Stop" })).toBeDisabled();
    });

    it("shows a failed check during confirmation alongside the command message", () => {
      renderExample("confirmingLastCheckFailed");

      expect(screen.getByText("Waiting for the car…")).toBeInTheDocument();
      expectAlert("Last check failed", "The server is busy with another request.");
    });

    it("renders confirmed like the resting state", () => {
      renderExample("confirmedStart");

      expect(screen.getByText("On")).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Stop" })).toBeEnabled();
    });

    it("warns when unconfirmed, including the battery threshold, and allows repeating", () => {
      renderExample("unconfirmedStart");

      expect(screen.getByText("Off")).toBeInTheDocument();
      expectAlert("Not confirmed by the car", `${UNCONFIRMED} ${THRESHOLD}`);
      expect(screen.getByRole("button", { name: "Start" })).toBeEnabled();
    });

    it("leaves out the threshold sentence when the threshold is unknown", () => {
      renderExample("unconfirmedNoThreshold");

      expectAlert("Not confirmed by the car", UNCONFIRMED);
    });

    it("keeps commands disabled when unconfirmed with an unknown state", () => {
      renderExample("unconfirmedUnknown");

      expect(screen.getByText(/^Renault accepted the command/)).toBeInTheDocument();
      expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows a failed command with the previous state and allows trying again", () => {
      renderExample("failedStartBusy");

      expect(screen.getByText("Off")).toBeInTheDocument();
      expectAlert("Start failed", "The server is busy with another request.");
      expect(screen.getByRole("button", { name: "Start" })).toBeEnabled();
    });

    it("titles a failed stop", () => {
      renderExample("on", { command: { phase: "failed", action: "stop", code: "rate_limited" } });

      expectAlert("Stop failed", "Renault is limiting requests.");
    });
  });

  describe("error copy", () => {
    const COPY = {
      busy: "The server is busy with another request.",
      rate_limited: "Renault is limiting requests.",
      upstream_error: "Couldn't reach the car through Renault.",
      upstream_timeout: "Couldn't reach the car through Renault.",
      network: "Couldn't reach the server.",
      validation: "Server error.",
      not_found: "Server error.",
      internal: "Server error.",
      unknown: "Server error.",
    } satisfies Record<DisplayErrorCode, string>;
    const cases = Object.entries(COPY) as [DisplayErrorCode, string][];

    it.each(cases)("shows %s as %j for a failed command", (code, copy) => {
      renderExample("off", { command: { phase: "failed", action: "start", code } });

      expectAlert("Start failed", copy);
    });

    it.each(cases)("shows %s as %j for a failed check", (code, copy) => {
      renderExample("noStatus", { status: { kind: "error", code, retrying: false } });

      expectAlert("Last check failed", copy);
    });
  });
});
