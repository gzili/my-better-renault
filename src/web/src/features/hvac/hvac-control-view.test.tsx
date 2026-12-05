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
const liveRegion = () => screen.getByRole("status");
// Visible text only: the live region repeats the command message for screen readers.
const visible = (text: string | RegExp) => screen.getByText(text, { ignore: "[role=status], script, style" });
const queryVisible = (text: string | RegExp) =>
  screen.queryByText(text, { ignore: "[role=status], script, style" });

// Title and description are separate elements of one alert box.
const expectAlert = (title: string, description: string) => {
  const titleElement = visible(title);
  expect(titleElement.parentElement).toContainElement(visible(description));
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
      expect(visible("Off")).toBeInTheDocument();
      expect(visible("Outside -5 °C")).toBeInTheDocument();
      expect(visible("Last reported 4 minutes ago")).toBeInTheDocument();
      expect(visible("Checked less than a minute ago")).toBeInTheDocument();

      await userEvent.click(screen.getByRole("button", { name: "Start" }));
      expect(onOpen).toHaveBeenCalledOnce();
    });

    it("shows on, and Stop opens the drawer", async () => {
      const { onOpen } = renderExample("on");

      expect(visible("On")).toBeInTheDocument();
      await userEvent.click(screen.getByRole("button", { name: "Stop" }));
      expect(onOpen).toHaveBeenCalledOnce();
    });

    it("formats old times in days", () => {
      renderExample("offLongAgo");

      expect(visible("Last reported 2 days ago")).toBeInTheDocument();
      expect(visible("Checked yesterday")).toBeInTheDocument();
    });

    it("shows a dash for a missing temperature and omits a missing report time", () => {
      renderExample("offMissingFields");

      expect(visible("Outside —")).toBeInTheDocument();
      expect(queryVisible(/Last reported/)).not.toBeInTheDocument();
    });

    it("offers no command for an unknown state", () => {
      renderExample("unknown");

      expect(visible("Unknown")).toBeInTheDocument();
      expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows the failed first load with Retry, which refetches", async () => {
      const { onRetry } = renderExample("noStatus");

      expect(visible("Unavailable")).toBeInTheDocument();
      expect(visible("Outside —")).toBeInTheDocument();
      expectAlert("Last check failed", "Couldn't reach the car through Renault.");
      expect(queryVisible(/Checked/)).not.toBeInTheDocument();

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

      expect(visible("On")).toBeInTheDocument();
      expect(visible("Checked 6 minutes ago")).toBeInTheDocument();
      expectAlert("Last check failed", "Couldn't reach the car through Renault.");
      expect(screen.getByRole("button", { name: "Stop" })).toBeEnabled();
    });
  });

  describe("command phases", () => {
    it("shows sending with the action's button disabled", () => {
      renderExample("sendingStart");

      expect(visible("Off")).toBeInTheDocument();
      expect(visible("Sending command…")).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Start" })).toBeDisabled();
      expect(liveRegion()).toHaveTextContent("Sending command…");
    });

    it("shows confirming with the action's button disabled", () => {
      renderExample("confirmingStop");

      expect(visible("Waiting for the car…")).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Stop" })).toBeDisabled();
      expect(liveRegion()).toHaveTextContent("Waiting for the car…");
    });

    it("labels the in-flight button by the action, not by the reported state", () => {
      renderExample("sendingStart", { status: hvacControlExamples.on.status });

      expect(visible("On")).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Start" })).toBeDisabled();
    });

    it("keeps the in-flight button when a poll reports an unknown state", () => {
      renderExample("confirmingStop", { status: hvacControlExamples.unknown.status });

      expect(screen.getByRole("button", { name: "Stop" })).toBeDisabled();
    });

    it("shows a failed check during confirmation alongside the command message", () => {
      renderExample("confirmingLastCheckFailed");

      expect(visible("Waiting for the car…")).toBeInTheDocument();
      expectAlert("Last check failed", "The server is busy with another request.");
    });

    it("renders confirmed like the resting state and only announces it", () => {
      renderExample("confirmedStart");

      expect(visible("On")).toBeInTheDocument();
      expect(queryVisible("Climate control is on")).not.toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Stop" })).toBeEnabled();
      expect(liveRegion()).toHaveTextContent("Climate control is on");
    });

    it("announces a confirmed stop", () => {
      renderExample("confirmedStart", {
        status: hvacControlExamples.off.status,
        command: { phase: "confirmed", action: "stop" },
      });

      expect(liveRegion()).toHaveTextContent("Climate control is off");
    });

    it("announces nothing when idle", () => {
      renderExample("off");

      expect(liveRegion()).toBeEmptyDOMElement();
    });

    it("warns when unconfirmed, including the battery threshold, and allows repeating", () => {
      renderExample("unconfirmedStart");

      expect(visible("Off")).toBeInTheDocument();
      expectAlert("Not confirmed by the car", `${UNCONFIRMED} ${THRESHOLD}`);
      expect(screen.getByRole("button", { name: "Start" })).toBeEnabled();
      expect(liveRegion()).toHaveTextContent(`Not confirmed by the car. ${UNCONFIRMED} ${THRESHOLD}`);
    });

    it("leaves out the threshold sentence when the threshold is unknown", () => {
      renderExample("unconfirmedNoThreshold");

      expectAlert("Not confirmed by the car", UNCONFIRMED);
    });

    it("keeps commands disabled when unconfirmed with an unknown state", () => {
      renderExample("unconfirmedUnknown");

      expect(visible(/^Renault accepted the command/)).toBeInTheDocument();
      expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows a failed command with the previous state and allows trying again", () => {
      renderExample("failedStartBusy");

      expect(visible("Off")).toBeInTheDocument();
      expectAlert("Start failed", "The server is busy with another request.");
      expect(screen.getByRole("button", { name: "Start" })).toBeEnabled();
      expect(liveRegion()).toHaveTextContent("Start failed. The server is busy with another request.");
    });

    it("titles a failed stop", () => {
      renderExample("on", { command: { phase: "failed", action: "stop", code: "rate_limited" } });

      expectAlert("Stop failed", "Renault is limiting requests.");
    });

    it("leaves announcing to the polite live region, so alerts are not read twice", () => {
      renderExample("failedStartBusy", {
        status: { ...hvacControlExamples.off.status, refreshError: "busy" },
      });

      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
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
