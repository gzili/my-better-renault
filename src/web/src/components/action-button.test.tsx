import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { RetryButton } from "@/components/action-button";

describe("RetryButton", () => {
  it("calls onRetry when tapped", async () => {
    const onRetry = vi.fn();
    const { container } = render(<RetryButton retrying={false} onRetry={onRetry} />);

    await userEvent.click(screen.getByRole("button", { name: "Retry" }));

    expect(onRetry).toHaveBeenCalledOnce();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("is disabled while retrying", () => {
    render(<RetryButton retrying onRetry={vi.fn()} />);

    expect(screen.getByRole("button", { name: "Retry" })).toBeDisabled();
  });
});
