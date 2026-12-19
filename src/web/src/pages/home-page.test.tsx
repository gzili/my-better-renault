import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";
import { axe } from "vitest-axe";

import { HomePage } from "@/pages/home-page";
import {
  accepted,
  BATTERY_LEVELS,
  BATTERY_STATUS,
  batteryLevelsHandler,
  batteryStatusHandler,
  HVAC_STATUS_OFF,
  HVAC_STATUS_ON,
  hvacStartHandler,
  hvacStatusHandler,
  problem,
  setBatteryLevelsHandler,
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

  describe("the battery levels card", () => {
    const toggle = () => screen.getByRole("button", { name: "Battery levels" });
    const card = () => screen.queryByRole("region", { name: "Battery levels" });

    /** Counts levels requests; `respond` gets the request's index. */
    function levelsRequests(respond: (index: number) => Response = () => HttpResponse.json(BATTERY_LEVELS)) {
      const counter = { count: 0 };
      server.use(
        hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
        batteryLevelsHandler(() => respond(counter.count++)),
      );
      return counter;
    }

    async function raiseChargeLimit() {
      (await screen.findByRole("slider", { name: "Charge limit" })).focus();
      await userEvent.keyboard("{ArrowRight}");
    }

    it("sits above the climate card and loads the levels on the first open only", async () => {
      const requests = levelsRequests();
      const { container } = renderWithAppProviders(<HomePage />);
      await screen.findByRole("button", { name: "Start climate" });
      expect(card()).not.toBeInTheDocument();
      expect(requests.count).toBe(0);

      await userEvent.click(toggle());
      await screen.findByText("Charge limit: 80%");
      expect(card()?.compareDocumentPosition(screen.getByRole("region", { name: "Climate" }))).toBe(
        Node.DOCUMENT_POSITION_FOLLOWING,
      );
      expect(await axe(container)).toHaveNoViolations();

      await userEvent.click(toggle());
      expect(card()).not.toBeInTheDocument();
      await userEvent.click(toggle());
      expect(screen.getByText("Charge limit: 80%")).toBeInTheDocument();
      expect(requests.count).toBe(1);
    });

    it("is refetched by the refresh FAB only while open", async () => {
      const requests = levelsRequests();
      renderWithAppProviders(<HomePage />);
      const refresh = screen.getByRole("button", { name: "Refresh" });
      await userEvent.click(toggle());
      await screen.findByText("Charge limit: 80%");

      await userEvent.click(refresh);
      await waitFor(() => {
        expect(requests.count).toBe(2);
      });

      await userEvent.click(toggle());
      let batteryRequests = 0;
      server.use(
        batteryStatusHandler(() => {
          batteryRequests++;
          return HttpResponse.json(BATTERY_STATUS);
        }),
      );
      await userEvent.click(refresh);
      await waitFor(() => {
        expect(batteryRequests).toBe(1);
      });
      expect(requests.count).toBe(2);
    });

    it("offers Retry after a failed first load, and Retry fetches the levels", async () => {
      levelsRequests((i) => (i === 0 ? problem("busy") : HttpResponse.json(BATTERY_LEVELS)));
      renderWithAppProviders(<HomePage />);

      await userEvent.click(toggle());
      await userEvent.click(await screen.findByRole("button", { name: "Retry" }));

      expect(await screen.findByText("Charge limit: 80%")).toBeInTheDocument();
    });

    it("drops unsaved edits when closed", async () => {
      levelsRequests();
      renderWithAppProviders(<HomePage />);
      await userEvent.click(toggle());
      await raiseChargeLimit();
      expect(screen.getByText("Charge limit: 85%")).toBeInTheDocument();

      await userEvent.click(toggle());
      await userEvent.click(toggle());

      expect(screen.getByText("Charge limit: 80%")).toBeInTheDocument();
    });

    it("saves both levels and stays open while waiting for the car, with climate still available", async () => {
      let body: unknown;
      levelsRequests();
      server.use(
        setBatteryLevelsHandler(async ({ request }) => {
          body = await request.json();
          return accepted();
        }),
      );
      renderWithAppProviders(<HomePage />);
      await userEvent.click(toggle());
      await raiseChargeLimit();

      await userEvent.click(screen.getByRole("button", { name: "Save" }));

      expect(await screen.findByRole("button", { name: "Waiting for the car…" })).toBeDisabled();
      expect(body).toEqual({ reserveLevel: 15, chargeLimit: 85 });
      expect(toggle()).toBeDisabled();
      expect(screen.getByRole("button", { name: "Start climate" })).toBeEnabled();
    });

    it("shows a failed save in the card, which can be closed again", async () => {
      levelsRequests();
      server.use(setBatteryLevelsHandler(() => problem("rate_limited")));
      renderWithAppProviders(<HomePage />);
      await userEvent.click(toggle());
      await raiseChargeLimit();

      await userEvent.click(screen.getByRole("button", { name: "Save" }));

      expect(await screen.findByText("Save failed")).toBeInTheDocument();
      expect(screen.getByText("Renault is limiting requests.")).toBeInTheDocument();
      expect(toggle()).toBeEnabled();
    });
  });
});
