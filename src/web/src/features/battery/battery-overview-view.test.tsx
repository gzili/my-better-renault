import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { BatteryOverviewView } from "@/features/battery/battery-overview-view";
import { batteryOverviewExamples } from "@/features/battery/battery-overview-view.examples";

type Example = keyof typeof batteryOverviewExamples;

function renderExample(name: Example) {
  const onRetry = vi.fn();
  const result = render(<BatteryOverviewView {...batteryOverviewExamples[name]} onRetry={onRetry} />);
  return { ...result, onRetry };
}

const section = () => screen.getByRole("region", { name: "Battery" });
// The caption's halves are separate nowrap spans; the whole line is their paragraph.
const caption = () => screen.getByText(/^Reported/).parentElement;

describe("BatteryOverviewView", () => {
  it.each(Object.keys(batteryOverviewExamples) as Example[])(
    "renders %s without accessibility violations",
    async (name) => {
      const { container } = renderExample(name);
      expect(await axe(container)).toHaveNoViolations();
    },
  );

  it("shows a busy skeleton with the car illustration while loading", () => {
    const { container } = renderExample("loading");

    expect(section()).toHaveAttribute("aria-busy", "true");
    expect(container.querySelector('img[src="/renault/car.webp"]')).toBeInTheDocument();
    expect(screen.queryByText(/Checked/)).not.toBeInTheDocument();
  });

  it("shows the level, the range floored to whole km and both times, with no action", () => {
    renderExample("loaded");

    expect(section()).not.toHaveAttribute("aria-busy");
    expect(screen.getByText("85% (241 km)")).toBeInTheDocument();
    expect(caption()).toHaveTextContent("Reported 4 minutes ago · Checked just now");
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("says the car is unplugged", () => {
    renderExample("loaded");

    expect(screen.getByText("Unplugged")).toBeInTheDocument();
  });

  it.each([
    ["charging", "Charging · 1 h 25 min left"],
    ["chargingNoTimeLeft", "Charging"],
    ["scheduled", "Waiting for scheduled charge"],
    ["waitingForPower", "Plugged in, waiting for power"],
    ["notCharging", "Plugged in, not charging"],
    ["complete", "Charge complete"],
    ["problem", "Charging problem"],
    ["unknown", "Charging state unknown"],
  ] satisfies [Example, string][])("shows the %s line under the values", (name, line) => {
    renderExample(name);

    expect(screen.getByText(line)).toBeInTheDocument();
    expect(screen.getByText("85% (241 km)")).toBeInTheDocument();
  });

  it("shows the time left as reported, not counted down on the phone's clock", () => {
    const example = batteryOverviewExamples.charging;
    render(
      <BatteryOverviewView
        {...example}
        now={new Date(example.now.getTime() + 60 * 60_000)}
        onRetry={vi.fn()}
      />,
    );

    expect(screen.getByText("Charging · 1 h 25 min left")).toBeInTheDocument();
  });

  it("keeps the last charge state when a refresh fails", () => {
    const example = batteryOverviewExamples.charging;
    render(
      <BatteryOverviewView
        status={{ ...example.status, refreshError: "upstream_timeout" }}
        now={example.now}
        onRetry={vi.fn()}
      />,
    );

    expect(screen.getByText("Charging · 1 h 25 min left")).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent("Last check failed");
  });

  it("shows the failed first load with Retry, which refetches, and keeps the car illustration", async () => {
    const { onRetry, container } = renderExample("noStatus");

    expect(container.querySelector('img[src="/renault/car.webp"]')).toBeInTheDocument();
    expect(screen.getByText("N/A")).toBeInTheDocument();
    expect(screen.queryByText(/km/)).not.toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent("Last check failed");
    expect(screen.queryByText(/Checked/)).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Retry" }));
    expect(onRetry).toHaveBeenCalledOnce();
  });

  it("disables Retry while retrying and keeps the last error", () => {
    renderExample("noStatusRetrying");

    expect(screen.getByRole("button", { name: "Retry" })).toBeDisabled();
    expect(screen.getByRole("alert")).toHaveTextContent("Last check failed");
  });

  it("keeps the values and the last successful check time when a refresh fails", () => {
    renderExample("lastCheckFailed");

    expect(screen.getByText("85% (241 km)")).toBeInTheDocument();
    expect(caption()).toHaveTextContent("Reported 4 minutes ago · Checked 6 minutes ago");
    expect(screen.getByRole("alert")).toHaveTextContent("Last check failed");
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});
