import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";

import { BatteryCard } from "@/features/battery/battery-card";
import { BATTERY_STATUS, batteryStatusHandler, problem } from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderWithAppProviders } from "@/test/render-with-app-providers";

const section = () => screen.getByRole("region", { name: "Battery" });

describe("BatteryCard", () => {
  it("shows a skeleton, then the reported battery, from one request", async () => {
    let requests = 0;
    server.use(
      batteryStatusHandler(() => {
        requests++;
        return HttpResponse.json(BATTERY_STATUS);
      }),
    );

    renderWithAppProviders(<BatteryCard />);

    expect(section()).toHaveAttribute("aria-busy", "true");
    expect(await screen.findByText("85%")).toBeInTheDocument();
    expect(screen.getByText("241 km")).toBeInTheDocument();
    expect(requests).toBe(1);
  });

  it("offers Retry after a failed first load, and Retry fetches the battery", async () => {
    server.use(
      batteryStatusHandler(() => problem("busy"), { once: true }),
      batteryStatusHandler(() => HttpResponse.json(BATTERY_STATUS)),
    );

    renderWithAppProviders(<BatteryCard />);

    expect(await screen.findByText("The server is busy with another request.")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Retry" }));

    expect(await screen.findByText("85%")).toBeInTheDocument();
    expect(screen.queryByText("Last check failed")).not.toBeInTheDocument();
  });
});
