import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import type { CommandPhase } from "@/features/hvac/command-phase";
import { HvacButtonView, type HvacButtonViewProps } from "@/features/hvac/hvac-button-view";
import { hvacButtonExamples } from "@/features/hvac/hvac-button-view.examples";

type Example = keyof typeof hvacButtonExamples;

function renderExample(name: Example, overrides: Partial<HvacButtonViewProps> = {}) {
  const onOpen = vi.fn();
  const result = render(<HvacButtonView {...hvacButtonExamples[name]} onOpen={onOpen} {...overrides} />);
  return { ...result, onOpen };
}

describe("HvacButtonView", () => {
  it.each(Object.keys(hvacButtonExamples) as Example[])(
    "renders %s without accessibility violations",
    async (name) => {
      const { container } = renderExample(name);
      expect(await axe(container)).toHaveNoViolations();
    },
  );

  it("offers no button while loading", () => {
    const { container } = renderExample("loading");

    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    expect(container).not.toBeEmptyDOMElement();
  });

  it("is disabled and names no action without a status", () => {
    renderExample("noStatus");

    expect(screen.getByRole("button", { name: "Climate" })).toBeDisabled();
  });

  it("opens Start while inactive", async () => {
    const { onOpen } = renderExample("inactive");

    await userEvent.click(screen.getByRole("button", { name: "Start climate" }));
    expect(onOpen).toHaveBeenCalledExactlyOnceWith("start");
  });

  it("opens Stop while active", async () => {
    const { onOpen } = renderExample("active");

    await userEvent.click(screen.getByRole("button", { name: "Stop climate" }));
    expect(onOpen).toHaveBeenCalledExactlyOnceWith("stop");
  });

  it.each(["sending", "confirming"] as const)(
    "is disabled while %s and named by the command, not by the reported state",
    (phase) => {
      renderExample("active", { command: { phase, action: "start" } });

      expect(screen.getByRole("button", { name: "Start climate" })).toBeDisabled();
    },
  );

  it.each<CommandPhase>([
    { phase: "confirmed", action: "start" },
    { phase: "unconfirmed", action: "stop" },
    { phase: "failed", action: "stop", code: "busy" },
  ])("offers the reported state's action again once the command is $phase", (command) => {
    renderExample("active", { command });

    expect(screen.getByRole("button", { name: "Stop climate" })).toBeEnabled();
  });
});
