import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";

import { HvacControl } from "@/features/hvac/hvac-control";
import { HVAC_STATUS_OFF, HVAC_STATUS_ON, hvacStatusHandler, problem } from "@/test/api-handlers";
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
    expect(screen.getByText("Outside -5 °C")).toBeInTheDocument();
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
});
