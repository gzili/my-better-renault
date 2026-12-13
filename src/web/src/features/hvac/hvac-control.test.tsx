import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";

import { HvacControl } from "@/features/hvac/hvac-control";
import {
  accepted,
  BATTERY_STATUS,
  batteryStatusHandler,
  HVAC_STATUS_OFF,
  HVAC_STATUS_ON,
  hvacStartHandler,
  hvacStatusHandler,
  hvacStopHandler,
  problem,
} from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderWithAppProviders } from "@/test/render-with-app-providers";

const section = () => screen.getByRole("region", { name: "Climate control" });

describe("HvacControl", () => {
  it("shows a skeleton, then the reported status, from one request", async () => {
    let requests = 0;
    server.use(
      hvacStatusHandler(() => {
        requests++;
        return HttpResponse.json(HVAC_STATUS_ON);
      }),
    );

    renderWithAppProviders(<HvacControl />);

    expect(section()).toHaveAttribute("aria-busy", "true");
    expect(await screen.findByRole("button", { name: "Stop" })).toBeEnabled();
    expect(screen.getByText("On")).toBeInTheDocument();
    expect(screen.getByText("Internal temperature -5 °C")).toBeInTheDocument();
    expect(requests).toBe(1);
  });

  it("offers Retry after a failed first load, and Retry fetches the status", async () => {
    server.use(
      hvacStatusHandler(() => problem("busy"), { once: true }),
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
    );

    renderWithAppProviders(<HvacControl />);

    await userEvent.click(await screen.findByRole("button", { name: "Retry" }));

    expect(await screen.findByRole("button", { name: "Start" })).toBeEnabled();
    expect(screen.queryByText("Last check failed")).not.toBeInTheDocument();
  });

  it("shows a request that never got a response as a network error", async () => {
    server.use(hvacStatusHandler(() => HttpResponse.error()));

    renderWithAppProviders(<HvacControl />);

    expect(await screen.findByText("Couldn't reach the server.")).toBeInTheDocument();
  });

  it("keeps the shown status when a refresh fails", async () => {
    server.use(
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_ON), { once: true }),
      hvacStatusHandler(() => problem("rate_limited")),
    );

    const { queryClient } = renderWithAppProviders(<HvacControl />);
    await screen.findByRole("button", { name: "Stop" });

    await queryClient.refetchQueries();

    await waitFor(() => {
      expect(screen.getByText("Last check failed")).toBeInTheDocument();
    });
    expect(screen.getByText("Renault is limiting requests.")).toBeInTheDocument();
    expect(screen.getByText("On")).toBeInTheDocument();
  });

  describe("commands", () => {
    afterEach(() => {
      localStorage.clear();
    });

    it("Start opens the drawer at the saved temperature, sends the chosen one and saves it", async () => {
      localStorage.setItem("mbr.hvac.lastTemperature", "23");
      let body: unknown;
      server.use(
        hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
        hvacStartHandler(async ({ request }) => {
          body = await request.json();
          return accepted();
        }),
      );
      renderWithAppProviders(<HvacControl />);

      await userEvent.click(await screen.findByRole("button", { name: "Start" }));
      const drawer = await screen.findByRole("dialog", { name: "Start climate control" });
      expect(within(drawer).getByText("23 °C")).toBeInTheDocument();
      await userEvent.click(within(drawer).getByRole("button", { name: "Increase temperature" }));
      await userEvent.click(within(drawer).getByRole("button", { name: "Start" }));

      expect(await screen.findByText("Waiting for the car…")).toBeInTheDocument();
      expect(body).toEqual({ temperature: 24 });
      expect(localStorage.getItem("mbr.hvac.lastTemperature")).toBe("24");
    });

    it("feeds the battery level to the Start drawer's low-battery warning", async () => {
      server.use(
        hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
        batteryStatusHandler(() => HttpResponse.json({ ...BATTERY_STATUS, batteryLevel: 12 })),
      );
      renderWithAppProviders(<HvacControl />);

      await userEvent.click(await screen.findByRole("button", { name: "Start" }));
      const drawer = await screen.findByRole("dialog", { name: "Start climate control" });

      expect(await within(drawer).findByText(/^Battery 12% is at or below/)).toBeInTheDocument();
    });

    it("Stop asks for confirmation, then sends Stop", async () => {
      let stops = 0;
      server.use(
        hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_ON)),
        hvacStopHandler(() => {
          stops++;
          return accepted();
        }),
      );
      renderWithAppProviders(<HvacControl />);

      await userEvent.click(await screen.findByRole("button", { name: "Stop" }));
      const drawer = await screen.findByRole("dialog", { name: "Stop climate control?" });
      await userEvent.click(within(drawer).getByRole("button", { name: "Stop" }));

      expect(await screen.findByText("Waiting for the car…")).toBeInTheDocument();
      expect(stops).toBe(1);
    });

    it("Cancel sends nothing and keeps the saved temperature", async () => {
      let starts = 0;
      server.use(
        hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
        hvacStartHandler(() => {
          starts++;
          return accepted();
        }),
      );
      renderWithAppProviders(<HvacControl />);

      await userEvent.click(await screen.findByRole("button", { name: "Start" }));
      const drawer = await screen.findByRole("dialog", { name: "Start climate control" });
      await userEvent.click(within(drawer).getByRole("button", { name: "Increase temperature" }));
      await userEvent.click(within(drawer).getByRole("button", { name: "Cancel" }));

      expect(screen.queryByText("Sending command…")).not.toBeInTheDocument();
      expect(starts).toBe(0);
      expect(localStorage.getItem("mbr.hvac.lastTemperature")).toBeNull();
    });

    it("shows a rejected command as failed", async () => {
      server.use(
        hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
        hvacStartHandler(() => problem("busy")),
      );
      renderWithAppProviders(<HvacControl />);

      await userEvent.click(await screen.findByRole("button", { name: "Start" }));
      const drawer = await screen.findByRole("dialog", { name: "Start climate control" });
      await userEvent.click(within(drawer).getByRole("button", { name: "Start" }));

      expect(await screen.findByText("Start failed")).toBeInTheDocument();
      expect(screen.getByText("The server is busy with another request.")).toBeInTheDocument();
    });
  });
});
