import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse } from "msw";

import { HvacCard } from "@/features/hvac/hvac-card";
import { HVAC_STATUS_OFF, HVAC_STATUS_ON, hvacStatusHandler, problem } from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderWithAppProviders } from "@/test/render-with-app-providers";

const section = () => screen.getByRole("region", { name: "Climate" });

describe("HvacCard", () => {
  it("shows a skeleton, then the reported status, from one request", async () => {
    let requests = 0;
    server.use(
      hvacStatusHandler(() => {
        requests++;
        return HttpResponse.json(HVAC_STATUS_ON);
      }),
    );

    renderWithAppProviders(<HvacCard phase={{ phase: "idle" }} />);

    expect(section()).toHaveAttribute("aria-busy", "true");
    expect(await screen.findByText("Active")).toBeInTheDocument();
    expect(screen.getByText("Internal -5 °C")).toBeInTheDocument();
    expect(requests).toBe(1);
  });

  it("offers Retry after a failed first load, and Retry fetches the status", async () => {
    server.use(
      hvacStatusHandler(() => problem("busy"), { once: true }),
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_OFF)),
    );

    renderWithAppProviders(<HvacCard phase={{ phase: "idle" }} />);

    await userEvent.click(await screen.findByRole("button", { name: "Retry" }));

    expect(await screen.findByText("Inactive")).toBeInTheDocument();
    expect(screen.queryByText("Last check failed")).not.toBeInTheDocument();
  });

  it("shows a request that never got a response as a network error", async () => {
    server.use(hvacStatusHandler(() => HttpResponse.error()));

    renderWithAppProviders(<HvacCard phase={{ phase: "idle" }} />);

    expect(await screen.findByText("Couldn't reach the server.")).toBeInTheDocument();
  });

  it("keeps the shown status when a refresh fails", async () => {
    server.use(
      hvacStatusHandler(() => HttpResponse.json(HVAC_STATUS_ON), { once: true }),
      hvacStatusHandler(() => problem("rate_limited")),
    );

    const { queryClient } = renderWithAppProviders(<HvacCard phase={{ phase: "idle" }} />);
    await screen.findByText("Active");

    await queryClient.refetchQueries();

    await waitFor(() => {
      expect(screen.getByText("Last check failed")).toBeInTheDocument();
    });
    expect(screen.getByText("Renault is limiting requests.")).toBeInTheDocument();
    expect(screen.getByText("Active")).toBeInTheDocument();
  });
});
