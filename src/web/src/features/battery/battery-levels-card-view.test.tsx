import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { BatteryLevelsCardView } from "@/features/battery/battery-levels-card-view";
import { batteryLevelsCardExamples } from "@/features/battery/battery-levels-card-view.examples";

type Example = keyof typeof batteryLevelsCardExamples;

function renderExample(name: Example) {
  const onSave = vi.fn();
  const onRetry = vi.fn();
  const view = (example: Example) => (
    <BatteryLevelsCardView {...batteryLevelsCardExamples[example]} onSave={onSave} onRetry={onRetry} />
  );
  const { container, rerender } = render(view(name));
  return {
    container,
    onSave,
    onRetry,
    /** New props for the same card, which keeps its edits. */
    update: (next: Example) => {
      rerender(view(next));
    },
  };
}

const slider = (name: string) => screen.getByRole("slider", { name });
const save = () => screen.getByRole("button", { name: "Save" });

async function press(sliderName: string, key: string) {
  slider(sliderName).focus();
  await userEvent.keyboard(key);
}

const expectLevels = (reserveLevel: number, chargeLimit: number) => {
  expect(screen.getByText(`Reserve level: ${reserveLevel}%`)).toBeInTheDocument();
  expect(slider("Reserve level")).toHaveAttribute("aria-valuenow", String(reserveLevel));
  expect(screen.getByText(`Charge limit: ${chargeLimit}%`)).toBeInTheDocument();
  expect(slider("Charge limit")).toHaveAttribute("aria-valuenow", String(chargeLimit));
};

const expectAlert = (title: string, description: RegExp) => {
  expect(screen.getByText(title).parentElement).toHaveTextContent(description);
};

describe("BatteryLevelsCardView", () => {
  it.each(Object.keys(batteryLevelsCardExamples) as Example[])(
    "renders %s without accessibility violations",
    async (name) => {
      const { container } = renderExample(name);
      expect(await axe(container)).toHaveNoViolations();
    },
  );

  it("is busy and offers nothing while loading", () => {
    renderExample("loading");

    expect(screen.getByRole("region", { name: "Battery levels" })).toHaveAttribute("aria-busy", "true");
    expect(screen.queryByRole("slider")).not.toBeInTheDocument();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });

  it("offers only Retry when the levels never loaded", async () => {
    const { onRetry } = renderExample("noLevels");

    expectAlert("Last check failed", /Couldn't reach the car through Renault\./);
    expect(screen.queryByRole("slider")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Retry" }));
    expect(onRetry).toHaveBeenCalledOnce();
  });

  it("shows the reported levels with nothing to save, and only our own check time", () => {
    renderExample("unchanged");

    expectLevels(15, 80);
    expect(save()).toBeDisabled();
    expect(screen.getByText("Checked 2 minutes ago")).toBeInTheDocument();
    expect(screen.queryByText(/Reported/)).not.toBeInTheDocument();
  });

  it("limits each level to the car's range, in steps of 5", async () => {
    renderExample("unchanged");

    await press("Reserve level", "{ArrowRight}");
    expectLevels(20, 80);
    await press("Reserve level", "{End}");
    await press("Charge limit", "{End}");
    expectLevels(45, 100);
    await press("Reserve level", "{Home}");
    await press("Charge limit", "{Home}");
    expectLevels(15, 55);
  });

  it("saves both levels, the untouched one as reported", async () => {
    const { onSave } = renderExample("unchanged");

    await press("Charge limit", "{ArrowRight}");
    await userEvent.click(save());

    expect(onSave).toHaveBeenCalledExactlyOnceWith({ reserveLevel: 15, chargeLimit: 85 });
  });

  it("has nothing to save once a level is moved back to the reported one", async () => {
    renderExample("unchanged");

    await press("Charge limit", "{ArrowRight}");
    expect(save()).toBeEnabled();
    await press("Charge limit", "{ArrowLeft}");
    expect(save()).toBeDisabled();
  });

  it("keeps an edit through a refresh, while the untouched level follows the car", () => {
    const { update } = renderExample("edited");

    update("editedOtherLevelReported");

    expectLevels(30, 90);
    expect(save()).toBeEnabled();
  });

  it.each([
    ["sending", "Sending command…"],
    ["confirming", "Waiting for the car…"],
  ] as const)("locks the sent levels while %s, with the progress on the button", (name, progress) => {
    renderExample(name);

    expectLevels(15, 90);
    expect(slider("Reserve level")).toHaveAttribute("data-disabled");
    expect(slider("Charge limit")).toHaveAttribute("data-disabled");
    expect(screen.getByRole("button", { name: progress })).toBeDisabled();
  });

  it("has no edits left after a confirmed save", () => {
    const { update } = renderExample("confirming");

    update("confirmed");
    expectLevels(15, 90);
    expect(save()).toBeDisabled();

    // Changed back elsewhere, e.g. in the official app: a leftover edit would show 90% again.
    update("unchanged");
    expectLevels(15, 80);
    expect(save()).toBeDisabled();
  });

  it("warns about an unconfirmed save and lets it be repeated", async () => {
    const { onSave } = renderExample("unconfirmed");

    expectAlert("Not confirmed by the car", /refresh to check\.$/);
    expectLevels(15, 90);
    await userEvent.click(save());
    expect(onSave).toHaveBeenCalledExactlyOnceWith({ reserveLevel: 15, chargeLimit: 90 });
  });

  it("shows a failed save and lets it be repeated", async () => {
    const { onSave } = renderExample("failed");

    expectAlert("Save failed", /The server is busy with another request\./);
    expectLevels(15, 90);
    await userEvent.click(save());
    expect(onSave).toHaveBeenCalledOnce();
  });

  it("keeps the levels when a refresh fails", () => {
    renderExample("lastCheckFailed");

    expectLevels(15, 80);
    expectAlert("Last check failed", /Couldn't reach the car through Renault\./);
  });
});
