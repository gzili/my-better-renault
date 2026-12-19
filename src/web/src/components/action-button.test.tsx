import { render, screen } from "@testing-library/react";
import { axe } from "vitest-axe";

import { ActionButton } from "@/components/action-button";

describe("ActionButton", () => {
  it("shows its icon and is enabled by default", async () => {
    const { container } = render(<ActionButton aria-label="Climate">icon</ActionButton>);

    expect(screen.getByRole("button", { name: "Climate" })).toBeEnabled();
    expect(screen.getByText("icon")).toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("is disabled while busy and replaces the icon", () => {
    render(
      <ActionButton aria-label="Climate" busy>
        icon
      </ActionButton>,
    );

    expect(screen.getByRole("button", { name: "Climate" })).toBeDisabled();
    expect(screen.queryByText("icon")).not.toBeInTheDocument();
  });
});
