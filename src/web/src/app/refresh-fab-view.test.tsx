import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { RefreshFabView } from "@/app/refresh-fab-view";

function renderFab(refreshing: boolean) {
  const onRefresh = vi.fn();
  const { container } = render(<RefreshFabView refreshing={refreshing} onRefresh={onRefresh} />);
  return { container, onRefresh };
}

describe("RefreshFabView", () => {
  it.each([false, true])("renders (refreshing: %s) without accessibility violations", async (refreshing) => {
    const { container } = renderFab(refreshing);

    expect(await axe(container)).toHaveNoViolations();
  });

  it("is a Refresh button", () => {
    renderFab(false);

    expect(screen.getByRole("button", { name: "Refresh" })).toBeEnabled();
  });

  it("stays enabled while refreshing", () => {
    renderFab(true);

    // A tap joins the in-flight fetch and fetches whatever is idle (docs/architecture.md#frontend-data-fetching).
    expect(screen.getByRole("button", { name: "Refresh" })).toBeEnabled();
  });

  it.each([false, true])("refreshes on tap (refreshing: %s)", async (refreshing) => {
    const { onRefresh } = renderFab(refreshing);

    await userEvent.click(screen.getByRole("button", { name: "Refresh" }));

    expect(onRefresh).toHaveBeenCalledOnce();
  });
});
