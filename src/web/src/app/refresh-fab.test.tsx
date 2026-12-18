import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";

import { RefreshFab } from "@/app/refresh-fab";
import { BatteryOverview } from "@/features/battery/battery-overview";
import { HvacControl } from "@/features/hvac/hvac-control";
import {
  BATTERY_STATUS,
  batteryStatusHandler,
  deferred,
  HVAC_STATUS_OFF,
  HVAC_STATUS_ON,
  hvacStatusHandler,
} from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderWithAppProviders } from "@/test/render-with-app-providers";

const fab = () => screen.getByRole("button", { name: "Refresh" });
// The view's busy icon; the FAB's accessible name stays "Refresh" either way.
const spinning = () => fab().querySelector("[class*='animate-spin']") !== null;

function renderPage() {
  return renderWithAppProviders(
    <>
      <BatteryOverview />
      <HvacControl />
      <RefreshFab />
    </>,
  );
}

describe("RefreshFab", () => {
  it("refetches the page's queries on tap", async () => {
    server.use(
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF), { once: true }),
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_ON)),
      batteryStatusHandler(() => HttpResponse.json(BATTERY_STATUS), { once: true }),
      batteryStatusHandler(() => HttpResponse.json({ ...BATTERY_STATUS, batteryLevel: 84 })),
    );
    renderPage();
    await screen.findByRole("button", { name: "Start" });
    await screen.findByText("85% (241 km)");

    await userEvent.click(fab());

    expect(await screen.findByRole("button", { name: "Stop" })).toBeEnabled();
    expect(await screen.findByText("84% (241 km)")).toBeInTheDocument();
  });

  it("is busy while a fetch is in flight, and a tap joins it instead of restarting it", async () => {
    const response = deferred();
    let requests = 0;
    server.use(
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF), { once: true }),
      hvacStatusHandler(async () => {
        requests++;
        await response.promise;
        return HttpResponse.json(HVAC_STATUS_ON);
      }),
    );
    renderPage();
    await screen.findByRole("button", { name: "Start" });
    expect(spinning()).toBe(false);

    // Stands in for a confirmation poll: a refetch of data already shown.
    await userEvent.click(fab());
    await waitFor(() => {
      expect(requests).toBe(1);
    });
    expect(spinning()).toBe(true);

    await userEvent.click(fab());
    response.release();

    await screen.findByRole("button", { name: "Stop" });
    expect(spinning()).toBe(false);
    expect(requests).toBe(1);
  });
});
