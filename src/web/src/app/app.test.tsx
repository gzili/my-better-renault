import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import type { BlockingErrorCode } from "@/api/api-error";
import { App } from "@/app/app";
import { hvacStatusHandler, problem } from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderWithAppProviders } from "@/test/render-with-app-providers";

describe("App", () => {
  it.each<{ code: BlockingErrorCode; heading: string }>([
    { code: "auth_required", heading: "Not logged in to Renault" },
    { code: "renault_not_configured", heading: "Renault not configured" },
  ])("replaces the page with the blocked screen on $code", async ({ code, heading }) => {
    server.use(hvacStatusHandler(() => problem(code)));

    renderWithAppProviders(<App />);

    expect(await screen.findByRole("heading", { name: heading })).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Climate control" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Refresh" })).not.toBeInTheDocument();
  });

  it("reloads the page from the blocked screen", async () => {
    server.use(hvacStatusHandler(() => problem("auth_required")));
    renderWithAppProviders(<App />);
    const button = await screen.findByRole("button", { name: "Reload" });
    // Only now: MSW resolves the relative request URL against the real location.
    const reload = vi.fn();
    vi.spyOn(globalThis, "location", "get").mockReturnValue({ reload } as Partial<Location> as Location);

    await userEvent.click(button);

    expect(reload).toHaveBeenCalledOnce();
  });
});
