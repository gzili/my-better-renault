import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { StopDrawer } from "@/features/hvac/stop-drawer";

function renderDrawer() {
  const onOpenChange = vi.fn();
  const onStop = vi.fn();
  render(<StopDrawer open onOpenChange={onOpenChange} onStop={onStop} />);
  return { onOpenChange, onStop };
}

describe("StopDrawer", () => {
  it("renders without accessibility violations", async () => {
    renderDrawer();
    // The drawer portals to <body>, outside the render container.
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("asks for confirmation", () => {
    renderDrawer();

    expect(screen.getByRole("dialog", { name: "Stop climate control?" })).toHaveAccessibleDescription(
      "The car stops heating or cooling the cabin.",
    );
  });

  it("Stop stops and closes the drawer", async () => {
    const { onStop, onOpenChange } = renderDrawer();

    await userEvent.click(screen.getByRole("button", { name: "Stop" }));

    expect(onStop).toHaveBeenCalledOnce();
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("Cancel closes the drawer without stopping", async () => {
    const { onStop, onOpenChange } = renderDrawer();

    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));

    expect(onOpenChange).toHaveBeenCalledWith(false);
    expect(onStop).not.toHaveBeenCalled();
  });
});
