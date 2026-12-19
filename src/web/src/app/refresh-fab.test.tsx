import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";

import { HomePage } from "@/pages/home-page";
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

describe("RefreshFab", () => {
  it("refetches the page's queries on tap", async () => {
    server.use(
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF), { once: true }),
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_ON)),
      batteryStatusHandler(() => HttpResponse.json(BATTERY_STATUS), { once: true }),
      batteryStatusHandler(() => HttpResponse.json({ ...BATTERY_STATUS, batteryLevel: 84 })),
    );
    renderWithAppProviders(<HomePage />);
    await screen.findByRole("button", { name: "Start climate" });
    await screen.findByText("85% (241 km)");

    await userEvent.click(fab());

    expect(await screen.findByRole("button", { name: "Stop climate" })).toBeEnabled();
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
    renderWithAppProviders(<HomePage />);
    await screen.findByRole("button", { name: "Start climate" });
    expect(spinning()).toBe(false);

    // Stands in for a confirmation poll: a refetch of data already shown.
    await userEvent.click(fab());
    await waitFor(() => {
      expect(requests).toBe(1);
    });
    expect(spinning()).toBe(true);

    await userEvent.click(fab());
    response.release();

    await screen.findByRole("button", { name: "Stop climate" });
    expect(spinning()).toBe(false);
    expect(requests).toBe(1);
  });
});
