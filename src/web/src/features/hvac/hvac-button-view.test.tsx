import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import type { CommandPhase } from "@/commands/command-phase";
import { HvacButtonView, type HvacButtonViewProps } from "@/features/hvac/hvac-button-view";
import { hvacButtonExamples } from "@/features/hvac/hvac-button-view.examples";
import type { HvacCommand } from "@/features/hvac/queries";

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
    (kind) => {
      renderExample("active", { phase: { kind, command: { action: "start", temperature: 21 } } });

      expect(screen.getByRole("button", { name: "Start climate" })).toBeDisabled();
    },
  );

  it.each<CommandPhase<HvacCommand>>([
    { kind: "confirmed", command: { action: "start", temperature: 21 } },
    { kind: "unconfirmed", command: { action: "stop" } },
    { kind: "failed", command: { action: "stop" }, code: "busy" },
  ])("offers the reported state's action again once the command is $kind", (phase) => {
    renderExample("active", { phase });

    expect(screen.getByRole("button", { name: "Stop climate" })).toBeEnabled();
  });
});
