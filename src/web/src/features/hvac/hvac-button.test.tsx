import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";

import { HvacButton } from "@/features/hvac/hvac-button";
import { useHvacCommand } from "@/features/hvac/use-hvac-command";
import {
  accepted,
  BATTERY_STATUS,
  batteryStatusHandler,
  HVAC_STATUS_OFF,
  HVAC_STATUS_ON,
  hvacStartHandler,
  hvacStatusHandler,
  hvacStopHandler,
} from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderWithAppProviders } from "@/test/render-with-app-providers";

/** Stands in for the page, which owns the command. */
function HvacButtonWithCommand() {
  return <HvacButton command={useHvacCommand()} />;
}

// jsdom never ends the drawer's exit animation, so the page behind it stays aria-hidden.
const buttonBehindDrawer = (name: string) => screen.getByRole("button", { name, hidden: true });

describe("HvacButton", () => {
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
    renderWithAppProviders(<HvacButtonWithCommand />);

    await userEvent.click(await screen.findByRole("button", { name: "Start climate" }));
    const drawer = await screen.findByRole("dialog", { name: "Start climate control" });
    expect(within(drawer).getByText("23 °C")).toBeInTheDocument();
    await userEvent.click(within(drawer).getByRole("button", { name: "Increase temperature" }));
    await userEvent.click(within(drawer).getByRole("button", { name: "Start" }));

    await waitFor(() => {
      expect(body).toEqual({ temperature: 24 });
    });
    expect(buttonBehindDrawer("Start climate")).toBeDisabled();
    expect(localStorage.getItem("mbr.hvac.lastTemperature")).toBe("24");
  });

  it("feeds the battery level to the Start drawer's low-battery warning", async () => {
    server.use(
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
      batteryStatusHandler(() => HttpResponse.json({ ...BATTERY_STATUS, batteryLevel: 12 })),
    );
    renderWithAppProviders(<HvacButtonWithCommand />);

    await userEvent.click(await screen.findByRole("button", { name: "Start climate" }));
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
    renderWithAppProviders(<HvacButtonWithCommand />);

    await userEvent.click(await screen.findByRole("button", { name: "Stop climate" }));
    const drawer = await screen.findByRole("dialog", { name: "Stop climate control?" });
    await userEvent.click(within(drawer).getByRole("button", { name: "Stop" }));

    await waitFor(() => {
      expect(stops).toBe(1);
    });
    expect(buttonBehindDrawer("Stop climate")).toBeDisabled();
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
    renderWithAppProviders(<HvacButtonWithCommand />);

    await userEvent.click(await screen.findByRole("button", { name: "Start climate" }));
    const drawer = await screen.findByRole("dialog", { name: "Start climate control" });
    await userEvent.click(within(drawer).getByRole("button", { name: "Increase temperature" }));
    await userEvent.click(within(drawer).getByRole("button", { name: "Cancel" }));

    expect(buttonBehindDrawer("Start climate")).toBeEnabled();
    expect(starts).toBe(0);
    expect(localStorage.getItem("mbr.hvac.lastTemperature")).toBeNull();
  });
});
