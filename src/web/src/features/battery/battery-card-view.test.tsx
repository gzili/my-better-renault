import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { BatteryCardView } from "@/features/battery/battery-card-view";
import { batteryCardExamples } from "@/features/battery/battery-card-view.examples";

type Example = keyof typeof batteryCardExamples;

function renderExample(name: Example) {
  const onRetry = vi.fn();
  const result = render(<BatteryCardView {...batteryCardExamples[name]} onRetry={onRetry} />);
  return { ...result, onRetry };
}

const section = () => screen.getByRole("region", { name: "Battery" });

describe("BatteryCardView", () => {
  it.each(Object.keys(batteryCardExamples) as Example[])(
    "renders %s without accessibility violations",
    async (name) => {
      const { container } = renderExample(name);
      expect(await axe(container)).toHaveNoViolations();
    },
  );

  it("shows a busy skeleton with the real heading while loading", () => {
    renderExample("loading");

    expect(section()).toHaveAttribute("aria-busy", "true");
    expect(screen.getByRole("heading", { name: "Battery" })).toBeInTheDocument();
    expect(screen.queryByText(/Checked/)).not.toBeInTheDocument();
  });

  it("shows the level, the range floored to whole km and both times, with no action", () => {
    renderExample("loaded");

    expect(section()).not.toHaveAttribute("aria-busy");
    expect(screen.getByText("85%")).toBeInTheDocument();
    expect(screen.getByText("241 km")).toBeInTheDocument();
    expect(screen.getByText("Last reported 4 minutes ago")).toBeInTheDocument();
    expect(screen.getByText("Checked less than a minute ago")).toBeInTheDocument();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows no charge state while unplugged", () => {
    renderExample("loaded");

    expect(screen.queryByText(/charg|plugged/i)).not.toBeInTheDocument();
  });

  it.each([
    ["charging", "Charging · 1 h 25 min left"],
    ["chargingNoTimeLeft", "Charging"],
    ["scheduled", "Waiting for scheduled charge"],
    ["notCharging", "Plugged in, not charging"],
    ["complete", "Charge complete"],
    ["problem", "Charging problem"],
    ["unknown", "Charging state unknown"],
  ] satisfies [Example, string][])("shows the %s line under the values", (name, line) => {
    renderExample(name);

    expect(screen.getByText(line)).toBeInTheDocument();
    expect(screen.getByText("85%")).toBeInTheDocument();
    expect(screen.getByText("241 km")).toBeInTheDocument();
  });

  it("shows the time left as reported, not counted down on the phone's clock", () => {
    const example = batteryCardExamples.charging;
    render(
      <BatteryCardView {...example} now={new Date(example.now.getTime() + 60 * 60_000)} onRetry={vi.fn()} />,
    );

    expect(screen.getByText("Charging · 1 h 25 min left")).toBeInTheDocument();
  });

  it("keeps the last charge state when a refresh fails", () => {
    const example = batteryCardExamples.charging;
    render(
      <BatteryCardView
        status={{ ...example.status, refreshError: "upstream_timeout" }}
        now={example.now}
        onRetry={vi.fn()}
      />,
    );

    expect(screen.getByText("Charging · 1 h 25 min left")).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent("Last check failed");
  });

  it("shows the failed first load with Retry, which refetches", async () => {
    const { onRetry } = renderExample("noStatus");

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

    expect(screen.getByText("85%")).toBeInTheDocument();
    expect(screen.getByText("Checked 6 minutes ago")).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent("Last check failed");
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});
