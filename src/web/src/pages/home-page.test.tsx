import { screen } from "@testing-library/react";
import { HttpResponse } from "msw";
import { axe } from "vitest-axe";

import { HomePage } from "@/pages/home-page";
import { HVAC_STATUS_ON, hvacStatusHandler } from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderWithAppProviders } from "@/test/render-with-app-providers";

describe("HomePage", () => {
  it("composes the battery overview, the HVAC control and the refresh FAB without accessibility violations", async () => {
    server.use(hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_ON)));

    const { container } = renderWithAppProviders(<HomePage />);

    expect(screen.getByRole("heading", { name: "Renault 5" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Refresh" })).toBeInTheDocument();
    await screen.findByRole("button", { name: "Stop" });
    await screen.findByText("85% (241 km)");
    expect(await axe(container)).toHaveNoViolations();
  });
});
