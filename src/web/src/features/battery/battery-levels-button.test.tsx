import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { BatteryLevelsButton } from "@/features/battery/battery-levels-button";

const button = () => screen.getByRole("button", { name: "Battery levels" });

describe("BatteryLevelsButton", () => {
  it.each([
    ["opens the closed card", false],
    ["closes the open card", true],
  ])("%s", async (_, open) => {
    const onOpenChange = vi.fn();
    const { container } = render(
      <BatteryLevelsButton open={open} onOpenChange={onOpenChange} saving={false} />,
    );
    expect(button()).toHaveAttribute("aria-expanded", String(open));
    expect(await axe(container)).toHaveNoViolations();

    await userEvent.click(button());

    expect(onOpenChange).toHaveBeenCalledExactlyOnceWith(!open);
  });

  it("cannot close the card while saving", () => {
    render(<BatteryLevelsButton open onOpenChange={vi.fn()} saving />);

    expect(button()).toBeDisabled();
  });
});
