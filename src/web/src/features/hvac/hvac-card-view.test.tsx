import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { HvacCardView, type HvacCardViewProps } from "@/features/hvac/hvac-card-view";
import { hvacCardExamples } from "@/features/hvac/hvac-card-view.examples";
import type { DisplayErrorCode } from "@/lib/error-copy";

type Example = keyof typeof hvacCardExamples;

function renderExample(name: Example, overrides: Partial<HvacCardViewProps> = {}) {
  const onRetry = vi.fn();
  const result = render(<HvacCardView {...hvacCardExamples[name]} onRetry={onRetry} {...overrides} />);
  return { ...result, onRetry };
}

const section = () => screen.getByRole("region", { name: "Climate" });

const expectStatusLine = (text: string) => {
  expect(screen.getByText(/^(Active|Inactive)$/).parentElement).toHaveTextContent(text);
};

// Title and description are separate elements of one alert box.
const expectAlert = (title: string, description: string) => {
  const titleElement = screen.getByText(title);
  expect(titleElement.parentElement).toContainElement(screen.getByText(description));
};

const UNCONFIRMED =
  "Renault accepted the command, but the car hasn't reported back within 60 s. The status shown may be out of date — refresh to check.";
const THRESHOLD = "If the battery is at or below 15%, the car may refuse climate control.";

describe("HvacCardView", () => {
  it.each(Object.keys(hvacCardExamples) as Example[])(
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
      expect(screen.getByRole("heading", { name: "Climate" })).toBeInTheDocument();
      expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows inactive with the internal temperature and both times", () => {
      renderExample("off");

      expect(section()).not.toHaveAttribute("aria-busy");
      expectStatusLine("Inactive · Internal -5 °C");
      expect(screen.getByText("Reported 4 minutes ago")).toBeInTheDocument();
      expect(screen.getByText("Checked just now")).toBeInTheDocument();
    });

    it("shows active, and leaves starting and stopping to the action button", () => {
      renderExample("on");

      expectStatusLine("Active · Internal -5 °C");
      expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows the failed first load with Retry, which refetches", async () => {
      const { onRetry } = renderExample("noStatus");

      expect(screen.getByText("N/A")).toBeInTheDocument();
      expect(screen.queryByText(/Internal/)).not.toBeInTheDocument();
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

      expectStatusLine("Active · Internal -5 °C");
      expect(screen.getByText("Checked 6 minutes ago")).toBeInTheDocument();
      expectAlert("Last check failed", "Couldn't reach the car through Renault.");
    });
  });

  describe("command phases", () => {
    it("shows sending in place of the temperature, after the last reported state", () => {
      renderExample("sendingStart");

      expectStatusLine("Inactive · Sending command…");
      expect(screen.queryByText(/Internal/)).not.toBeInTheDocument();
    });

    it("shows confirming in place of the temperature, after the last reported state", () => {
      renderExample("confirmingStop");

      expectStatusLine("Active · Waiting for the car…");
      expect(screen.queryByText(/Internal/)).not.toBeInTheDocument();
    });

    it("shows a failed check during confirmation alongside the progress", () => {
      renderExample("confirmingLastCheckFailed");

      expectStatusLine("Inactive · Waiting for the car…");
      expectAlert("Last check failed", "The server is busy with another request.");
    });

    it("renders confirmed like the resting state", () => {
      renderExample("confirmedStart");

      expectStatusLine("Active · Internal -5 °C");
    });

    it("warns when unconfirmed, including the battery threshold", () => {
      renderExample("unconfirmedStart");

      expectStatusLine("Inactive · Internal -5 °C");
      expectAlert("Not confirmed by the car", `${UNCONFIRMED} ${THRESHOLD}`);
    });

    it("shows a failed command with the previous state", () => {
      renderExample("failedStartBusy");

      expectStatusLine("Inactive · Internal -5 °C");
      expectAlert("Start failed", "The server is busy with another request.");
    });

    it("titles a failed stop", () => {
      renderExample("on", { phase: { kind: "failed", command: { action: "stop" }, code: "rate_limited" } });

      expectAlert("Stop failed", "Renault is limiting requests.");
    });
  });

  describe("error copy", () => {
    const COPY = {
      busy: "The server is busy with another request.",
      rate_limited: "Renault is limiting requests.",
      upstream_error: "Couldn't reach the car through Renault.",
      upstream_timeout: "Couldn't reach the car through Renault.",
      unexpected_response: "Unexpected response from Renault.",
      network: "Couldn't reach the server.",
      validation: "Server error.",
      not_found: "Server error.",
      internal: "Server error.",
      unknown: "Server error.",
    } satisfies Record<DisplayErrorCode, string>;
    const cases = Object.entries(COPY) as [DisplayErrorCode, string][];

    it.each(cases)("shows %s as %j for a failed command", (code, copy) => {
      renderExample("off", {
        phase: { kind: "failed", command: { action: "start", temperature: 21 }, code },
      });

      expectAlert("Start failed", copy);
    });

    it.each(cases)("shows %s as %j for a failed check", (code, copy) => {
      renderExample("noStatus", { status: { kind: "error", code, retrying: false } });

      expectAlert("Last check failed", copy);
    });
  });
});
