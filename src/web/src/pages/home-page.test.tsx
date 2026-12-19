import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";
import { axe } from "vitest-axe";

import { HomePage } from "@/pages/home-page";
import {
  accepted,
  HVAC_STATUS_OFF,
  HVAC_STATUS_ON,
  hvacStartHandler,
  hvacStatusHandler,
  problem,
} from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderWithAppProviders } from "@/test/render-with-app-providers";

// jsdom never ends the drawer's exit animation, so the page behind it stays aria-hidden.
const buttonBehindDrawer = (name: string) => screen.getByRole("button", { name, hidden: true });

describe("HomePage", () => {
  it("composes the battery overview, the HVAC button and card, and the refresh FAB without accessibility violations", async () => {
    server.use(hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_ON)));

    const { container } = renderWithAppProviders(<HomePage />);

    expect(screen.getByRole("heading", { name: "Renault 5" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Refresh" })).toBeInTheDocument();
    await screen.findByRole("button", { name: "Stop climate" });
    expect(screen.getByRole("region", { name: "Climate" })).toBeInTheDocument();
    await screen.findByText("85% (241 km)");
    expect(await axe(container)).toHaveNoViolations();
  });

  describe("a command sent from the button", () => {
    afterEach(() => {
      localStorage.clear();
    });

    async function start() {
      renderWithAppProviders(<HomePage />);
      await userEvent.click(await screen.findByRole("button", { name: "Start climate" }));
      const drawer = await screen.findByRole("dialog", { name: "Start climate control" });
      await userEvent.click(within(drawer).getByRole("button", { name: "Start" }));
    }

    it("shows its progress in the card", async () => {
      server.use(
        hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
        hvacStartHandler(() => accepted()),
      );

      await start();

      expect(await screen.findByText("Waiting for the car…")).toBeInTheDocument();
      expect(buttonBehindDrawer("Start climate")).toBeDisabled();
    });

    it("shows its failure in the card and can be repeated", async () => {
      server.use(
        hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
        hvacStartHandler(() => problem("busy")),
      );

      await start();

      expect(await screen.findByText("Start failed")).toBeInTheDocument();
      expect(screen.getByText("The server is busy with another request.")).toBeInTheDocument();
      expect(buttonBehindDrawer("Start climate")).toBeEnabled();
    });
  });
});
